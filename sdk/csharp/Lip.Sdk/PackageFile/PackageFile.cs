using System.IO.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;

namespace Lip.Sdk.PackageFile;

/// Operations and constants of the module packagefile (protocol/lip-sdk.3.scd, "packagefile";
/// protocol/lip.toml.5.scd; protocol/state.json.5.scd).
public static class PackageFile {
  /// The state file path relative to a workspace: .lip/state.json.
  public const string StateFileName = ".lip/state.json";

  /// The journal file path relative to a workspace: .lip/journal.
  public const string JournalFileName = ".lip/journal";

  /// The workspace lock file path relative to a workspace: .lip/lock.
  public const string LockFileName = ".lip/lock";

  /// Parses a lip.toml document with its templates rendered (protocol/lip.toml.5.scd).
  public static PackageFileDocument Parse(byte[] text) {
    ArgumentNullException.ThrowIfNull(text);
    using JsonDocument doc = PackageFileParser.ParseToml(text);
    Mcmod.PackageFileDocument parsed = PackageFileParser.Parse(doc.RootElement);
    return FromInternal(parsed);
  }

  /// Reads the state file of workspace (protocol/state.json.5.scd); null when none exists.
  public static StateFile? ReadState(string workspace) {
    ArgumentNullException.ThrowIfNull(workspace);
    IFileSystem fs = SdkTestHooks.FileSystemForPath(workspace);
    LockFile? lockFile = new LockStore(fs).LoadSynchronously(workspace);
    return lockFile is null ? null : FromInternalState(lockFile);
  }

  /// Initializes lip.toml in directory (protocol/lip-pkg.1.scd, "lip pkg init").
  public static async Task<PackageFileDocument> InitAsync(
      string directory,
      InitOptions options,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(directory);
    ArgumentNullException.ThrowIfNull(options);
    if (!PackageIds.IsValid(options.Id)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"'{options.Id}' is not a valid package id.");
    }

    try {
      IFileSystem fs = SdkTestHooks.FileSystemForPath(directory);
      await PackageFiles.InitAsync(fs, directory, options.Id, cancellationToken);
      byte[] written = await fs.File.ReadAllBytesAsync(
          fs.Path.Join(directory, PackageFormat.FileName), cancellationToken);
      return Parse(written);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Package init was cancelled.", ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  /// Migrates tooth.json in directory to lip.toml (protocol/lip-compatibility.7.scd, "lip pkg
  /// migrate").
  public static async Task<PackageFileDocument> MigrateAsync(
      string directory,
      IAsker answer,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(directory);
    ArgumentNullException.ThrowIfNull(answer);
    try {
      IFileSystem fs = SdkTestHooks.FileSystemForPath(directory);
      IReadOnlyList<string> notes = await PackageFiles.MigrateAsync(
          fs, directory, new AskerInteraction(answer), cancellationToken);
      foreach (string note in notes) {
        answer.Note(note);
      }

      byte[] written = await fs.File.ReadAllBytesAsync(
          fs.Path.Join(directory, PackageFormat.FileName), cancellationToken);
      return Parse(written);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Package migration was cancelled.", ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  internal static PackageFileDocument FromInternal(Mcmod.PackageFileDocument doc) {
    JsonElement root = doc.Json;
    Info? info = null;
    if (root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("info", out JsonElement infoEl)
        && infoEl.ValueKind == JsonValueKind.Object) {
      string? name = infoEl.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String
          ? n.GetString()
          : null;
      string? desc = infoEl.TryGetProperty("description", out JsonElement d) && d.ValueKind == JsonValueKind.String
          ? d.GetString()
          : null;
      string? logo = infoEl.TryGetProperty("logo", out JsonElement l) && l.ValueKind == JsonValueKind.String
          ? l.GetString()
          : null;
      List<string> tags = [];
      if (infoEl.TryGetProperty("tags", out JsonElement t) && t.ValueKind == JsonValueKind.Array) {
        foreach (JsonElement tag in t.EnumerateArray()) {
          if (tag.ValueKind == JsonValueKind.String) {
            tags.Add(tag.GetString()!);
          }
        }
      }

      info = new Info(name, desc, tags, logo);
    }

    List<VariantEntries> variants = [];
    foreach ((string variantName, IReadOnlyList<PackageEntry> entries) in doc.Variants) {
      List<Entry> mappedEntries = [];
      foreach (PackageEntry e in entries) {
        List<Dependency> deps = [];
        if (e.Json.ValueKind == JsonValueKind.Object
            && e.Json.TryGetProperty("deps", out JsonElement depsEl)
            && depsEl.ValueKind == JsonValueKind.Object) {
          foreach (JsonProperty prop in depsEl.EnumerateObject()) {
            if (prop.Value.ValueKind == JsonValueKind.String) {
              deps.Add(new Dependency(prop.Name, prop.Value.GetString()!));
            }
          }
        }

        List<Asset> assets = [
          .. e.Assets.Select(a => new Asset(
              a.Type.ToToml(),
              a.Urls,
              a.Src,
              [.. a.Placements.Select(p => new Place(p.Src, p.Dest))])),
        ];
        List<string> preserve = [.. e.PreserveFiles.Select(g => g.Pattern)];
        List<string> purge = [.. e.RemoveFiles.Select(g => g.Pattern)];
        Hooks hooks = new(
            e.Hooks.PreInstall, e.Hooks.PostInstall, e.Hooks.PreUninstall, e.Hooks.PostUninstall);
        mappedEntries.Add(new Entry(
            e.Side.ToSpecString(), e.Platform, deps, e.Modpack, assets, preserve, purge, hooks));
      }

      variants.Add(new VariantEntries(variantName, mappedEntries));
    }

    return new PackageFileDocument(
        PackageFormat.Format, doc.Id, doc.Version.ToString(), info, variants, root.Clone());
  }

  internal static StateFile FromInternalState(LockFile lockFile) {
    LockFile disk = LockStore.ToFile(lockFile);
    StateGame? game = disk.Game is { } g ? new StateGame(g.Build, g.BuildHint) : null;
    List<StatePackage> packages = [];
    foreach (LockedPackage p in disk.Packages) {
      PackageFileDocument manifest = FromInternal(PackageFileParser.Parse(p.Manifest));
      List<Override> overrides = p.Overrides is null
          ? []
          : [.. p.Overrides.Select(o => new Override(o.Path, o.Owner, o.Backup, o.Executable))];
      IReadOnlyDictionary<string, JsonElement>? assetData = p.AssetData is { Count: > 0 }
          ? p.AssetData.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal)
          : null;
      packages.Add(new StatePackage(
          manifest, p.Variant, p.Explicit, p.Ref, p.Commit, p.Files, p.HooksConfirmed, overrides,
          assetData));
    }

    return new StateFile(disk.Format, disk.Side, disk.Platform, game, packages);
  }

  internal static LockFile ToInternalState(StateFile state) {
    LockedGame? game = state.Game is { } g
        ? new LockedGame { Build = g.Build, BuildHint = g.BuildHint }
        : null;
    List<LockedPackage> packages = [
      .. state.Packages.Select(p => new LockedPackage {
        Manifest = p.Manifest.RawJson,
        Variant = p.Variant,
        Explicit = p.Explicit,
        Ref = p.Ref,
        Commit = p.Commit,
        Files = [.. p.Files],
        AssetData = p.AssetData is { Count: > 0 }
            ? p.AssetData.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal)
            : null,
        HooksConfirmed = p.HooksConfirmed,
        Overrides = p.Overrides.Count == 0
            ? null
            : [.. p.Overrides.Select(o => new FileOverride {
              Path = o.Path,
              Owner = o.Owner,
              Backup = o.Backup,
              Executable = o.Executable,
            })],
      }),
    ];
    LockFile file = new() {
      Format = state.Format,
      Side = state.Side,
      Platform = state.Platform,
      Game = game,
      Packages = packages,
    };
    return LockStore.FromFile(file);
  }

  private sealed class AskerInteraction(IAsker asker) : IUserInteraction {
    public Task PrintInfo(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task PrintSuccess(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task PrintWarning(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task PrintError(string message) {
      asker.Note(message);
      return Task.CompletedTask;
    }

    public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) =>
        action(new Progress<double>());

    public Task ReportProgress(Host.Progress progress, string message) => Task.CompletedTask;

    public Task<string> Ask(string question) {
      string? answer = asker.AskValid(question, _ => null);
      return answer is null
          ? throw new CannotAskException($"Needs {question}, but no answer was provided.")
          : Task.FromResult(answer);
    }
  }
}

/// A parsed package file (protocol/lip.toml.5.scd; spelled PackageFileDocument so class PackageFile
/// holds the module operations).
public sealed class PackageFileDocument {
  internal PackageFileDocument(
      int format,
      string id,
      string version,
      Info? info,
      IReadOnlyList<VariantEntries> variants,
      JsonElement rawJson) {
    Format = format;
    Id = id;
    Version = version;
    Info = info;
    Variants = variants;
    RawJson = rawJson;
  }

  internal JsonElement RawJson { get; }

  public int Format { get; }

  public string Id { get; }

  public string Version { get; }

  public Info? Info { get; }

  public IReadOnlyList<VariantEntries> Variants { get; }

  /// Serializes the package file back to TOML bytes.
  public byte[] Serialize() {
    JsonNode? node = JsonNode.Parse(RawJson.GetRawText());
    string toml = TomlJson.Serialize(node!.AsObject());
    return Encoding.UTF8.GetBytes(toml);
  }

  /// Selects the entry of variant for side and platform (protocol/lip-package.7.scd, "Resolution",
  /// step 2); null when none matches.
  public Entry? SelectEntry(string variant, string side, string platform) {
    ArgumentNullException.ThrowIfNull(variant);
    ArgumentNullException.ThrowIfNull(side);
    ArgumentNullException.ThrowIfNull(platform);
    VariantEntries? found = Variants.FirstOrDefault(v => v.Name == variant);
    return found?.Entries.FirstOrDefault(e => e.Side == side && e.Platform == platform);
  }
}

/// Human-readable metadata of a package file (protocol/lip.toml.5.scd, "Keys").
public sealed record Info(
    string? Name,
    string? Description,
    IReadOnlyList<string> Tags,
    string? Logo);

/// A variant name and its entries (protocol/lip.toml.5.scd, "Keys").
public sealed record VariantEntries(string Name, IReadOnlyList<Entry> Entries);

/// One entry of a variant (protocol/lip.toml.5.scd, "Keys").
public sealed record Entry(
    string Side,
    string Platform,
    IReadOnlyList<Dependency> Deps,
    bool Modpack,
    IReadOnlyList<Asset> Assets,
    IReadOnlyList<string> Preserve,
    IReadOnlyList<string> Purge,
    Hooks Hooks);

/// A dependency key and version range (protocol/lip.toml.5.scd, "Keys").
public sealed record Dependency(string Key, string Range);

/// An asset of an entry (protocol/lip.toml.5.scd, "Keys").
public sealed record Asset(
    string Type,
    IReadOnlyList<string> Urls,
    string? Src,
    IReadOnlyList<Place> Place);

/// One placement mapping of an asset (protocol/lip.toml.5.scd, "Places").
public sealed record Place(string Src, string Dest);

/// Hook commands of an entry (protocol/lip.toml.5.scd, "Keys").
public sealed record Hooks(
    IReadOnlyList<string> PreInstall,
    IReadOnlyList<string> PostInstall,
    IReadOnlyList<string> PreUninstall,
    IReadOnlyList<string> PostUninstall);

/// The state file .lip/state.json of a workspace (protocol/state.json.5.scd).
public sealed record StateFile(
    int Format,
    string Side,
    string Platform,
    StateGame? Game,
    IReadOnlyList<StatePackage> Packages);

/// The game recorded in a state file (protocol/state.json.5.scd, game): BuildHint is "", "windows"
/// or "linux".
public sealed record StateGame(string Build, string BuildHint);

/// An installed package recorded in a state file (protocol/state.json.5.scd).
public sealed record StatePackage(
    PackageFileDocument Manifest,
    string Variant,
    bool Explicit,
    string Ref,
    string? Commit,
    IReadOnlyList<string> Files,
    string? HooksConfirmed,
    IReadOnlyList<Override> Overrides,
    IReadOnlyDictionary<string, JsonElement>? AssetData = null);

/// A file of another installed package overridden by a package (protocol/state.json.5.scd).
public sealed record Override(string Path, string Owner, string Backup, bool Executable);

/// Options for PackageFile.InitAsync (protocol/lip-pkg.1.scd, "lip pkg init").
public sealed record InitOptions(string Id);

/// User prompt interface for PackageFile.MigrateAsync (protocol/lip-compatibility.7.scd, "lip pkg
/// migrate").
public interface IAsker {
  string? AskValid(string question, Func<string, string?> validate);

  void Note(string note);
}
