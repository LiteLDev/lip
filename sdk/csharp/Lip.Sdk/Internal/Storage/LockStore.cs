using System.IO.Abstractions;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Json;
using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Mcmod.Compat;
using Semver;

namespace Lip.Sdk.Internal.Storage;

/// Thrown when a state file exists but cannot be read.
internal class LockFormatException(string message, Exception? inner = null)
    : LipException(ErrorCodes.PkgInvalidState, message, inner);

internal partial class LockStore(IFileSystem fs) {
  /// The directory of lip's own files in the workspace root, and the files in it.
  public const string LipDirectory = ".lip";
  public const string FileName = "state.json";
  public const string StagedFileName = "state.json.tmp";
  public const string MutexFileName = "lock";
  public const string JournalFileName = "journal";
  public const string OverridesDirectory = "overrides";

  private static readonly JsonSerializerOptions _readOptions = new() {
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
  };


  private readonly IFileSystem _fs = fs;

  // Keeps reads of this process apart from replacing a state file, which fails on Windows while
  // the file is open.
  private static readonly SemaphoreSlim s_replacing = new(1);

  private async Task<byte[]> ReadBytes(string path) {
    if (_fs is not FileSystem) {
      return await _fs.File.ReadAllBytesAsync(path);
    }

    await s_replacing.WaitAsync();
    try {
      return await _fs.File.ReadAllBytesAsync(path);
    }
    finally {
      s_replacing.Release();
    }
  }

  /// The path of the workspace lock file (WorkspaceMutex), &lt;root&gt;/.lip/lock.
  public string GetMutexPath(string workspaceRoot) => LipPath(workspaceRoot, MutexFileName);

  /// The path of the journal (WorkspaceTransaction), &lt;root&gt;/.lip/journal.
  public string GetJournalPath(string workspaceRoot) => LipPath(workspaceRoot, JournalFileName);

  /// The directory of saved copies of overridden files, &lt;root&gt;/.lip/overrides.
  public string GetOverridesDirectory(string workspaceRoot) =>
      LipPath(workspaceRoot, OverridesDirectory);

  /// Removes files in .lip/overrides that no package in the state file references any more, and
  /// removes .lip/overrides when it is empty. Best effort; returns what could not be removed.
  public IReadOnlyList<Exception> PruneOverrides(string workspaceRoot, LockFile lockFile) {
    string directory = GetOverridesDirectory(workspaceRoot);
    if (!_fs.Directory.Exists(directory)) {
      return [];
    }

    HashSet<string> referenced = new(
        lockFile.Packages
            .Where(p => p.Overrides is not null)
            .SelectMany(p => p.Overrides!)
            .Select(o => o.Backup),
        StringComparer.OrdinalIgnoreCase);

    List<Exception> errors = [];
    try {
      foreach (string file in _fs.Directory.EnumerateFiles(directory)) {
        string name = _fs.Path.GetFileName(file);
        if (referenced.Contains(name)) {
          continue;
        }

        try {
          _fs.File.Delete(file);
          RunTrace.Write("workspace", $"Removed unreferenced override backup {name}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
          errors.Add(WorkspaceErrors.Wrap(ex, $"Cannot delete override backup '{file}'."));
        }
      }

      if (!_fs.Directory.EnumerateFileSystemEntries(directory).Any()) {
        _fs.Directory.Delete(directory);
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      errors.Add(WorkspaceErrors.Wrap(ex, $"Cannot clean override backups in '{directory}'."));
    }

    return errors;
  }

  private string LipPath(string workspaceRoot, string name) =>
      _fs.Path.Join(NormalizeRoot(workspaceRoot), LipDirectory, name);

  /// Returns null when none exists. Throws LockFormatException when the lock exists but cannot
  /// be read. A state file of linux-x64 is read as LinuxWorkspace reads it, which throws a
  /// LipException of the code ERR_PKG_INVALID_STATE when it cannot.
  public async Task<LockFile?> Load(string workspaceRoot) {
    string path = LipPath(NormalizeRoot(workspaceRoot), FileName);
    if (!_fs.File.Exists(path)) {
      RunTrace.Write("workspace", $"No state file at {path}: no packages are installed");
      return null;
    }

    byte[] bytes;
    try {
      bytes = await ReadBytes(path);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      throw WorkspaceErrors.Wrap(ex, $"Cannot read the state file '{path}'.");
    }

    return Read(bytes, path);
  }

  /// Load, reading the file synchronously: for what cannot wait, such as
  /// IGameProvider.Installed.
  public LockFile? LoadSynchronously(string workspaceRoot) {
    string path = LipPath(NormalizeRoot(workspaceRoot), FileName);
    if (!_fs.File.Exists(path)) {
      return null;
    }

    byte[] bytes;
    try {
      if (_fs is FileSystem) {
        s_replacing.Wait();
        try {
          bytes = _fs.File.ReadAllBytes(path);
        }
        finally {
          s_replacing.Release();
        }
      } else {
        bytes = _fs.File.ReadAllBytes(path);
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      throw WorkspaceErrors.Wrap(ex, $"Cannot read the state file '{path}'.");
    }

    return Read(bytes, path);
  }

  private static LockFile Read(byte[] bytes, string path) {
    LockFile lockFile = Parse(bytes, path);
    RunTrace.Write("workspace", $"Read the state file {path}: side {lockFile.Side},"
        + $" platform {lockFile.Platform}, {lockFile.Packages.Count} packages");
    // protocol/lip-compatibility.7.scd, "Workspaces of linux-x64".
    return lockFile.Platform == LinuxWorkspace.Platform
        && lockFile.Side == McmodSide.Server.ToSpecString()
        ? LinuxWorkspace.Read(lockFile, path)
        : lockFile;
  }

  /// Whether writing the lock would change the state file: whether there is none, or it holds
  /// another value (protocol/state.json.5.scd) than the lock, as it is in the file: that of
  /// linux-x64 is another than what Load reads of it.
  public async Task<bool> Differs(string workspaceRoot, LockFile lockFile) {
    string path = LipPath(NormalizeRoot(workspaceRoot), FileName);
    if (!_fs.File.Exists(path)) {
      return true;
    }

    try {
      using JsonDocument written = JsonFile.Parse(await _fs.File.ReadAllBytesAsync(path));
      return !JsonElement.DeepEquals(
          written.RootElement, ReflectionJson.SerializeToElement(ToFile(lockFile)));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
        or JsonException) {
      RunTrace.Write("workspace", $"Cannot compare the state file {path}: {ex.Message}");
      return true;
    }
  }

  /// Writes the lock: Stage, then CommitStaged.
  public async Task Save(string workspaceRoot, LockFile lockFile) {
    await Stage(workspaceRoot, lockFile);
    CommitStaged(workspaceRoot);
  }

  /// Writes the lock to &lt;root&gt;/.lip/state.json.tmp, replacing an earlier staged lock.
  public async Task Stage(string workspaceRoot, LockFile lockFile) {
    try {
      Validate(lockFile);
    }
    catch (LockFormatException ex) {
      throw new ArgumentException(
          "lip was about to write an invalid state file, and did not write it. This is a bug"
          + " in lip.",
          nameof(lockFile),
          ex);
    }

    string root = NormalizeRoot(workspaceRoot);
    CreateLipDirectory(root);
    string tempPath = LipPath(root, StagedFileName);

    byte[] bytes =
        JsonFile.SerializeToUtf8Bytes(ReflectionJson.SerializeToElement(ToFile(lockFile)));
    try {
      await _fs.File.WriteAllBytesAsync(tempPath, bytes);
      RunTrace.Write("workspace", $"Wrote the new state file {tempPath}"
          + $" ({lockFile.Packages.Count} packages)");
    }
    catch (Exception ex) {
      try {
        if (_fs.File.Exists(tempPath)) {
          _fs.File.Delete(tempPath);
        }
      }
      catch (Exception delete) when (delete is IOException or UnauthorizedAccessException) {
        // A staged state file is never read, and the next save replaces it.
        RunTrace.Write("workspace", $"Cannot delete {tempPath}: {delete.Message}");
      }

      if (ex is IOException or UnauthorizedAccessException) {
        throw new LipException(
            ErrorCodes.PkgOperationFailed, $"Cannot write the new state file '{tempPath}'.", ex);
      }

      throw;
    }
  }

  /// Moves the staged lock into place in one rename, the point at which an operation commits.
  /// Does nothing when no lock is staged. Throws only when the lock was not moved.
  ///
  /// The first state file of a workspace whose state file was derived from its
  /// tooth_lock.json replaces it: tooth_lock.json is deleted once the state file is in place
  /// (protocol/lip-compatibility.7.scd, "tooth_lock.json").
  public void CommitStaged(string workspaceRoot) {
    string root = NormalizeRoot(workspaceRoot);
    string path = LipPath(root, FileName);
    string tempPath = LipPath(root, StagedFileName);
    if (!_fs.File.Exists(tempPath)) {
      return;
    }

    bool migrated = !_fs.File.Exists(path) && ToothLockMigration.Read(_fs, root) is not null;
    try {
      if (_fs is FileSystem) {
        s_replacing.Wait();
        try {
          // A reader of another process, or of the host, may hold the file for a moment.
          for (int attempt = 0; ; attempt++) {
            try {
              _fs.File.Move(tempPath, path, overwrite: true);
              break;
            }
            catch (Exception ex) when (attempt < 5 && OperatingSystem.IsWindows()
                && ex is IOException or UnauthorizedAccessException
                && ex is not FileNotFoundException and not DirectoryNotFoundException) {
              Thread.Sleep(10 << attempt);
            }
          }
        }
        finally {
          s_replacing.Release();
        }
      } else {
        _fs.File.Move(tempPath, path, overwrite: true);
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"Cannot replace the state file '{path}' with the new one '{tempPath}'.",
          ex);
    }

    RunTrace.Write("workspace", $"Moved {tempPath} to {path}");
    if (!migrated) {
      return;
    }

    // The state file is in place; what follows must not fail the operation.
    string toothLock = _fs.Path.Join(root, ToothLockMigration.FileName);
    try {
      _fs.File.Delete(toothLock);
      RunTrace.Write("workspace", $"Deleted {toothLock}, which the state file replaces");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      // A tooth_lock.json is not read once the state file exists.
      RunTrace.Write("workspace", $"Cannot delete {toothLock}: {ex.Message}");
    }
  }

  /// Deletes the staged lock, if any.
  public void DiscardStaged(string workspaceRoot) {
    string tempPath = LipPath(NormalizeRoot(workspaceRoot), StagedFileName);
    if (!_fs.File.Exists(tempPath)) {
      return;
    }

    try {
      _fs.File.Delete(tempPath);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      throw WorkspaceErrors.Wrap(ex, $"Cannot delete the unused new state file '{tempPath}'.");
    }

    RunTrace.Write("workspace", $"Deleted {tempPath}");
  }

  /// Creates &lt;root&gt;/.lip, hidden like on other platforms, where its name hides it.
  public void CreateLipDirectory(string workspaceRoot) {
    string root = NormalizeRoot(workspaceRoot);
    string directory = _fs.Path.Join(root, LipDirectory);
    if (_fs.Directory.Exists(directory)) {
      return;
    }

    try {
      _fs.Directory.CreateDirectory(directory);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      throw WorkspaceErrors.Wrap(
          ex,
          $"Cannot create the directory '{directory}', where lip keeps the state file. Check"
          + " that you may write to the workspace.");
    }

    RunTrace.Write("workspace", $"Created {directory}");
    try {
      _fs.SetHidden(directory, true);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      // A visible .lip works the same.
    }
  }

  private string NormalizeRoot(string workspaceRoot) =>
      _fs.Path.TrimEndingDirectorySeparator(_fs.Path.GetFullPath(workspaceRoot));

  private static LockFile Parse(byte[] bytes, string path) {
    bool otherFormat = false;
    try {
      using JsonDocument document = JsonFile.Parse(bytes);
      JsonElement root = document.RootElement;
      if (root.ValueKind != JsonValueKind.Object) {
        throw new LockFormatException("The file is not a JSON object.");
      }

      int? format = PackageFileParser.Format(root);
      if (format != PackageFormat.Format) {
        otherFormat = format is not null;
        throw new LockFormatException(
            $"\"{PackageFormat.FormatKey}\" is "
            + (format is null ? "missing or not a number" : $"{format}")
            + $", but this version of lip reads only {PackageFormat.Format}. If another"
            + " version of lip wrote the file, use that version.");
      }

      // Before the required keys are read, so that a state file of lip before v0.40 gets the
      // rename instead of a missing "side".
      if (PackageFileParser.UsesOldEnvironmentKeys(root)) {
        otherFormat = true;
        throw new LockFormatException(
            $"The file {PackageFileParser.OldEnvironmentKeysReason}.");
      }

      // "commit" is omitted, not null, for a package that is not from a remote repository.
      if (root.TryGetProperty("packages", out JsonElement packages)
          && packages.ValueKind == JsonValueKind.Array) {
        int i = 0;
        foreach (JsonElement package in packages.EnumerateArray()) {
          if (package.ValueKind == JsonValueKind.Object
              && package.TryGetProperty("commit", out JsonElement commit)
              && commit.ValueKind != JsonValueKind.String) {
            throw new LockFormatException(
                $"packages[{i}].commit is {commit.ValueKind.ToString().ToLowerInvariant()}, but it"
                + " must be a string of 40 lowercase hexadecimal digits, or be left out.");
          }

          i++;
        }
      }

      LockFile lockFile = ReflectionJson.Deserialize<LockFile>(root, _readOptions)
          ?? throw new LockFormatException(
              "The file is null instead of a JSON object.");
      lockFile = NormalizeLegacyWorlds(root, lockFile);
      Validate(lockFile);
      return FromFile(lockFile);
    }
    catch (Exception ex) when (ex is JsonException or LockFormatException or ArgumentException
        or NotSupportedException or InvalidOperationException) {
      RunTrace.Write("workspace", $"Cannot read the state file {path}: {ex.Message}");
      throw new LockFormatException(otherFormat
          ? $"The state file '{path}' was written by a different version of lip, so this lip"
            + " cannot tell which packages are installed."
          : $"The state file '{path}' is invalid, so lip cannot tell which packages are"
            + " installed. If you edited it by hand, undo the change; if you have a copy of the"
            + " file, restore it.",
          ex);
    }
  }

  /// The lock in memory of the state file as it is read: its game, or the package of
  /// github.com/LiteLDev/bds or github.com/LiteLDev/minecraft that an earlier version of lip
  /// recorded, as the first package, a package without files (VirtualGame.Locked), and as Game.
  public static LockFile FromFile(LockFile file) {
    List<LockedPackage> packages = [.. file.Packages.Where(p => !VirtualGame.Is(p.Id))];
    LockedPackage? legacy = file.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id));
    McmodSideExtensions.TryParse(file.Side, out McmodSide side);
    LockedGame? game = file.Game ?? (legacy is null ? null : new LockedGame {
      // Its version, a game version (protocol/lip-package.7.scd, "Game versions").
      Build = SemVersion.TryParse(legacy.Version, SemVersionStyles.Strict, out SemVersion? old)
          ? VirtualGame.BuildOf(old)
          : legacy.Version,
      // The build of its source, or of its variant, as lip before the game record wrote it.
      BuildHint = VirtualGame.GameBuildHint(
          Ref.TryParse(legacy.Ref, out Ref? source, out _) && source.Variant != ""
              ? source.Variant
              : legacy.Variant,
          side),
    });
    if (game is null) {
      return file with { Game = null };
    }

    if (game.Build is null || VirtualGame.VersionOf(game.Build) is not { } version) {
      throw new LockFormatException(
          $"game.build is \"{game.Build}\", but it must be a build of the game, such as"
          + " \"1.21.132.3\".");
    }

    if (game.BuildHint is not ("" or VirtualGame.WindowsBuild or VirtualGame.LinuxBuild)
        || (side == McmodSide.Client && game.BuildHint != "")) {
      throw new LockFormatException($"game.build_hint is \"{game.BuildHint}\", but it must be"
          + (side == McmodSide.Client
              ? " \"\" in an instance."
              : " \"windows\" or \"linux\" (or \"\", read as \"windows\")."));
    }

    game = game with { BuildHint = VirtualGame.GameBuildHint(game.BuildHint, side) };
    packages.Insert(0, VirtualGame.Locked(
        version, game.BuildHint, new LipEnvironment(side, file.Platform)));
    return file with { Packages = packages, Game = game };
  }

  /// The state file of a lock in memory: its game, the package of VirtualGame.Id, as "game":
  /// Game when that package names one of its game versions with its build hint, otherwise the
  /// build of the version of that package (VirtualGame.BuildOf).
  public static LockFile ToFile(LockFile lockFile) {
    List<LockedPackage> cleanPackages = [
      .. lockFile.Packages
          .Where(p => !VirtualGame.Is(p.Id))
          .Select(p => p.AssetData is { Count: 0 } ? p with { AssetData = null } : p),
    ];
    LockedPackage? game = lockFile.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id));
    if (game is null) {
      return lockFile with { Packages = cleanPackages, Game = null };
    }

    McmodSideExtensions.TryParse(lockFile.Side, out McmodSide side);
    string hint = VirtualGame.GameBuildHint(
        Ref.TryParse(game.Ref, out Ref? source, out _) ? source.Variant : "", side);
    SemVersion version = SemVersion.Parse(game.Version, SemVersionStyles.Strict);
    return lockFile with {
      Packages = cleanPackages,
      Game = lockFile.Game is { } recorded && recorded.BuildHint == hint
          && VirtualGame.IsGameVersionOf(recorded.Build, version)
          ? recorded
          : new LockedGame { Build = VirtualGame.BuildOf(version), BuildHint = hint },
    };
  }

  /// Checks what state.schema.json requires beyond what deserializing checks.
  private static void Validate(LockFile lockFile) {
    if (lockFile.Packages is null) {
      throw new LockFormatException("\"packages\" is null, but it must be an array.");
    }

    if (lockFile.Format != PackageFormat.Format) {
      throw new LockFormatException(
          $"\"{PackageFormat.FormatKey}\" is {lockFile.Format}, but it must be"
          + $" {PackageFormat.Format}.");
    }

    if (lockFile.Side is null || !McmodSideExtensions.TryParse(lockFile.Side, out _)) {
      throw new LockFormatException(
          $"\"side\" is \"{lockFile.Side}\", but it must be \"server\" or \"client\".");
    }

    if (lockFile.Platform is null or "") {
      throw new LockFormatException(
          "\"platform\" is missing or empty, but it must be a runtime identifier such as"
          + " \"win-x64\".");
    }

    for (int i = 0; i < lockFile.Packages.Count; i++) {
      LockedPackage package = lockFile.Packages[i]
          ?? throw new LockFormatException($"packages[{i}] is null, but it must be an object.");
      string at = $"packages[{i}]";
      if (package.Files is null) {
        throw new LockFormatException($"{at}.files is null, but it must be an array of paths.");
      }

      int nullFile = package.Files.FindIndex(f => f is null);
      if (nullFile >= 0) {
        throw new LockFormatException(
            $"{at}.files[{nullFile}] is null, but it must be a workspace-relative path.");
      }

      if (package.Variant != "" && !Ref.IsValidVariant(package.Variant)) {
        throw new LockFormatException(
            $"{at}.variant is \"{package.Variant}\", which is not a valid variant name.");
      }

      if (package.Manifest.ValueKind != JsonValueKind.Object) {
        throw new LockFormatException(
            $"{at}.manifest is {package.Manifest.ValueKind.ToString().ToLowerInvariant()}, but it"
            + " must be the package file of the package, a mapping.");
      }

      try {
        _ = PackageFileParser.Parse(package.Manifest);
      }
      catch (PackageFormatException ex) {
        throw new LockFormatException(
            $"{at}.manifest, the package file of {DescribePackage(package)}, is not a valid"
            + " package file.",
            ex);
      }

      if (package.Commit is not null && !CommitRegex().IsMatch(package.Commit)) {
        throw new LockFormatException(
            $"{at}.commit is \"{package.Commit}\", but it must be 40 lowercase hexadecimal"
            + " digits.");
      }

      if (package.AssetData is not null) {
        foreach ((string assetType, JsonElement data) in package.AssetData) {
          if (data.ValueKind != JsonValueKind.Object) {
            throw new LockFormatException(
                $"{at}.asset_data[\"{assetType}\"] must be a JSON object.");
          }
        }
      }

      if (package.Overrides is not null) {
        for (int j = 0; j < package.Overrides.Count; j++) {
          FileOverride item = package.Overrides[j]
              ?? throw new LockFormatException(
                  $"{at}.overrides[{j}] is null, but it must be an object.");
          if (string.IsNullOrEmpty(item.Path)) {
            throw new LockFormatException(
                $"{at}.overrides[{j}].path is missing or empty.");
          }
          if (string.IsNullOrEmpty(item.Owner)) {
            throw new LockFormatException(
                $"{at}.overrides[{j}].owner is missing or empty.");
          }
          if (item.Backup is null || !Sha256Regex().IsMatch(item.Backup)) {
            throw new LockFormatException(
                $"{at}.overrides[{j}].backup is \"{item.Backup}\", but it must be 64 lowercase"
                + " hexadecimal digits.");
          }
        }
      }
    }
  }

  /// Normalizes deprecated legacy top-level "worlds" arrays into asset_data["mcworld"] =
  /// {"worlds": [...]} when asset_data["mcworld"] is absent (protocol/state.json.5.scd), and clones
  /// JsonElement values so they outlive the parsed JsonDocument.
  private static LockFile NormalizeLegacyWorlds(JsonElement root, LockFile lockFile) {
    if (!root.TryGetProperty("packages", out JsonElement packagesEl)
        || packagesEl.ValueKind != JsonValueKind.Array
        || lockFile.Packages is null) {
      return lockFile;
    }

    List<LockedPackage> normalized = new(lockFile.Packages.Count);
    int i = 0;
    foreach (JsonElement pkgEl in packagesEl.EnumerateArray()) {
      if (i >= lockFile.Packages.Count) {
        break;
      }

      LockedPackage pkg = lockFile.Packages[i];
      if (pkg is null) {
        normalized.Add(pkg!);
        i++;
        continue;
      }

      Dictionary<string, JsonElement>? assetData = pkg.AssetData is { Count: > 0 }
          ? pkg.AssetData.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal)
          : null;

      if (pkgEl.ValueKind == JsonValueKind.Object
          && pkgEl.TryGetProperty("worlds", out JsonElement worldsEl)
          && worldsEl.ValueKind != JsonValueKind.Null) {
        if (worldsEl.ValueKind != JsonValueKind.Array) {
          throw new LockFormatException($"packages[{i}].worlds must be an array of strings.");
        }

        List<string> worlds = [];
        int wIdx = 0;
        foreach (JsonElement w in worldsEl.EnumerateArray()) {
          if (w.ValueKind != JsonValueKind.String) {
            throw new LockFormatException($"packages[{i}].worlds[{wIdx}] must be a string.");
          }

          worlds.Add(w.GetString()!);
          wIdx++;
        }

        if (worlds.Count > 0 && (assetData is null || !assetData.ContainsKey("mcworld"))) {
          assetData ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal);
          System.Text.Json.Nodes.JsonObject mcworldObj = new() {
            ["worlds"] = new System.Text.Json.Nodes.JsonArray(
                [.. worlds.Select(w => (System.Text.Json.Nodes.JsonNode)w)]),
          };
          using JsonDocument doc = JsonDocument.Parse(mcworldObj.ToJsonString());
          assetData["mcworld"] = doc.RootElement.Clone();
        }
      }

      normalized.Add(pkg with { AssetData = assetData });
      i++;
    }

    return lockFile with { Packages = normalized };
  }

  /// The identity and version of a package for messages, as far as its manifest tells.
  private static string DescribePackage(LockedPackage package) =>
      package.Id == "" ? "a package" : $"{package.Identity} {package.Version}".TrimEnd();

  [GeneratedRegex(@"^[0-9a-f]{40}\z")]
  private static partial Regex CommitRegex();

  [GeneratedRegex(@"^[0-9a-f]{64}\z")]
  private static partial Regex Sha256Regex();
}
