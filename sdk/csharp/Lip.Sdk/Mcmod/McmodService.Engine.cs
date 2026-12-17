using System.Runtime.CompilerServices;
using Lip.Sdk.Engine;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.PackageFile;
using Semver;

namespace Lip.Sdk.Mcmod;

/// The operations of the engine beside install, uninstall, update and list (prot/lip-sdk.3.scd,
/// "engine"): plan, recover, hasJournal, adopt, and the local mods of the folders of mods/.
internal partial class McmodService {
  /// The changes that the dry run of Plan would make, in the flow of Plan only.
  private readonly AsyncLocal<StrongBox<IReadOnlyList<PlannedPackage>?>?> _planned = new();

  /// Runs Install (or, with update, Update) of packages as a dry run, and returns what it would
  /// do (step 3 of prot/lip-workspace.7.scd, "Carrying out an operation"), so that an application
  /// can check it before it runs it: the game it installs, first, then the packages it
  /// uninstalls, those it installs or replaces in installation order, and those of which only
  /// whether they are explicitly installed changes. Fails as the operation would.
  public async Task<IReadOnlyList<PlannedPackage>> Plan(
      bool update, IReadOnlyList<string> packages, OperationOptions options) {
    StrongBox<IReadOnlyList<PlannedPackage>?> planned = new();
    _planned.Value = planned;
    try {
      OperationOptions dryRun = options with { DryRun = true };
      _ = update ? await Update(packages, dryRun) : await Install(packages, dryRun);
    }
    finally {
      _planned.Value = null;
    }

    return planned.Value ?? [];
  }

  /// The changes of an operation (Plan): the game it installs, the packages it uninstalls, then
  /// those it installs or replaces, then those whose explicit installation alone changes.
  private static async Task<List<PlannedPackage>> Planned(
      Workspace workspace,
      IReadOnlyList<Change> changes,
      LockFile final,
      Candidate? gameInstall,
      LockedPackage? gameReplaced,
      LockedGame? gameRecord) {
    List<PlannedPackage> planned = [];
    if (gameInstall is not null) {
      planned.Add(new PlannedPackage(
          VirtualGame.Id,
          gameInstall.Package.Version.ToString(),
          gameReplaced is null ? PlannedActions.Install : PlannedActions.Replace,
          false,
          WantedGame(gameInstall.Package.Version, gameRecord ?? new LockedGame {
            Build = VirtualGame.BuildOf(gameInstall.Package.Version),
          })));
    }

    List<Candidate> installed = [
      .. changes.OfType<InstallChange>().Select(c => c.Candidate)
          .Where(c => !VirtualGame.Is(c.Package.Id)),
    ];
    bool Reinstalled(string identity) =>
        installed.Any(c => SameIdentity(c.Package.Identity, identity));
    foreach (UninstallChange change in changes.OfType<UninstallChange>()) {
      if (!VirtualGame.Is(change.Package.Id) && !Reinstalled(change.Package.Identity)) {
        planned.Add(new PlannedPackage(change.Package.Identity, change.Package.Version,
            PlannedActions.Uninstall, await RecordedFromToothJson(workspace, change.Package)));
      }
    }

    foreach (Candidate candidate in installed) {
      planned.Add(new PlannedPackage(
          candidate.Package.Identity,
          candidate.Package.Version.ToString(),
          workspace.Lock.Packages.Any(p => SameIdentity(p.Identity, candidate.Package.Identity))
              ? PlannedActions.Replace
              : PlannedActions.Install,
          ReadFrom(candidate) ?? false));
    }

    // A package installed again already shows its new explicit installation.
    foreach (LockedPackage package in final.Packages) {
      if (!VirtualGame.Is(package.Id) && !Reinstalled(package.Identity)
          && workspace.Lock.Packages.FirstOrDefault(
              p => SameIdentity(p.Identity, package.Identity)) is { } before
          && (before.Explicit != package.Explicit
              || (!string.Equals(before.Ref, package.Ref, StringComparison.Ordinal)
                  && package.Ref.Contains('@', StringComparison.Ordinal)))) {
        planned.Add(new PlannedPackage(package.Identity, package.Version, PlannedActions.Mark,
            await RecordedFromToothJson(workspace, before)));
      }
    }

    return planned;
  }

  /// Whether an installed package was read from a tooth.json: as its manifest records it, or,
  /// with role variants, as its shape or its archive tells (prot/lip-workspace.7.scd, "Role
  /// variants", rule 4); false when nothing tells.
  private static async Task<bool> RecordedFromToothJson(Workspace workspace, LockedPackage package) =>
      RoleVariants.Recorded(package.Manifest) is var recorded and not PackageOrigin.Unknown
          ? recorded == PackageOrigin.ToothJson
          : await OriginOf(workspace, package) == PackageOrigin.ToothJson;

  /// Whether an interrupted operation left its journal in the workspace, which the next
  /// operation finishes or undoes first (prot/lip-workspace.7.scd, "Carrying out an
  /// operation").
  public bool HasJournal() =>
      _fs.File.Exists(JournalPath(_fs.Path.GetFullPath(_workspaceRoot())));

  /// Takes the workspace lock and finishes or undoes what an interrupted operation left in the
  /// journal, as every operation does first. Returns whether there was such an operation.
  public async Task<bool> Recover(CancellationToken cancellationToken = default) {
    bool hasJournal = HasJournal();
    using WorkspaceMutex? mutex =
        await BeginOperation(new OperationOptions(CancellationToken: cancellationToken));
    return hasJournal;
  }

  /// Adopts the content of the workspace that no package owns (prot/lip-workspace.7.scd,
  /// "Adoption"), as every operation does first, and writes the state file when it adopted
  /// something. Returns the identities of the packages adopted.
  public async Task<IReadOnlyList<string>> Adopt(CancellationToken cancellationToken = default) {
    using WorkspaceMutex? mutex =
        await BeginOperation(new OperationOptions(CancellationToken: cancellationToken));
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    LockFile? recorded = await _lockStore.Load(root);
    LipEnvironment environment = DetermineEnvironment(recorded);
    LockFile lockFile = recorded ?? new LockFile {
      Side = environment.Side.ToSpecString(),
      Platform = environment.Platform,
      Packages = [],
    };
    LockFile adopted = await Adopt(root, lockFile, environment);
    if (ReferenceEquals(adopted, lockFile)) {
      return [];
    }

    cancellationToken.ThrowIfCancellationRequested();
    await _lockStore.Save(root, adopted);
    foreach (Exception error in _localContent.Prune(root, adopted)) {
      await _ui.PrintWarning(error.Message);
    }

    return [.. adopted.Packages.Skip(lockFile.Packages.Count).Select(p => p.Identity)];
  }

  /// Copies the files of a directory into the folder mods/&lt;folder&gt; of the workspace, as a
  /// mod that the user put there, in one transaction: the record of the content package of the
  /// mod that owns the folder, if any, is dropped first, so that the files belong to no package
  /// afterwards (and the next operation adopts them). A file that exists is replaced only when
  /// replace says so for its path relative to the directory; a manifest.json disabled as
  /// manifest.json.close stays disabled. Returns false, changing nothing, when folder is not the
  /// name of a folder, the state file is that of another side or platform, or the folder is
  /// owned by another package than such a content package, or by more than one.
  public async Task<bool> ImportModFolder(
      string folder, string directory, Func<string, bool> replace,
      CancellationToken cancellationToken = default) {
    if (!IsFolderName(folder)) {
      return false;
    }

    using WorkspaceMutex? mutex =
        await BeginOperation(new OperationOptions(CancellationToken: cancellationToken));
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    LockFile? recorded = await _lockStore.Load(root);
    if (!OfThisEngine(recorded)) {
      return false;
    }

    LipEnvironment environment = DetermineEnvironment(recorded);
    LockFile lockFile = recorded ?? new LockFile {
      Side = environment.Side.ToSpecString(),
      Platform = environment.Platform,
      Packages = [],
    };
    if (WithoutLocalModOwner(lockFile, folder, environment) is not { } next) {
      return false;
    }

    string source = _fs.Path.GetFullPath(directory);
    string target = _fs.Path.Join(root, "mods", folder);
    string manifest = _fs.Path.Join(target, PackageFormat.ModManifestFileName);
    string disabled = manifest + ".close";
    bool wasDisabled = _fs.File.Exists(disabled);
    using WorkspaceTransaction transaction = new(_fs, JournalPath(root));
    try {
      foreach (string file in _fs.Directory.EnumerateFiles(
          source, "*", SearchOption.AllDirectories)) {
        cancellationToken.ThrowIfCancellationRequested();
        string relative = _fs.Path.GetRelativePath(source, file).Replace('\\', '/');
        string destination = _fs.Path.Join(target, relative);
        bool disabledManifest = wasDisabled && _fs.Path.GetFullPath(destination) == manifest;
        if (disabledManifest) {
          destination = disabled;
        }

        if (!disabledManifest && _fs.File.Exists(destination) && !replace(relative)) {
          continue;
        }

        await using Stream content = _fs.File.OpenRead(file);
        await transaction.WriteFile(destination, content, cancellationToken);
      }

      if (wasDisabled && _fs.File.Exists(manifest)) {
        transaction.DeleteFile(manifest);
      }

      cancellationToken.ThrowIfCancellationRequested();
      await _lockStore.Stage(root, next);
      transaction.Commit();
      _lockStore.CommitStaged(root);
    }
    catch {
      transaction.Rollback(() => _lockStore.DiscardStaged(root));
      throw;
    }

    foreach (Exception error in transaction.Complete()
        .Concat(_localContent.Prune(root, next))) {
      await _ui.PrintWarning(error.Message);
    }

    return true;
  }

  /// Drops the record of the content package of the mod that owns the folder mods/&lt;folder&gt;,
  /// before the user deletes the whole folder, so that the state file does not record files that
  /// are gone. Returns false, changing nothing, when folder is not the name of a folder, the
  /// state file is that of another side or platform, or the folder is owned by another package than such a content package, or by more than one; true
  /// otherwise, also when no package owns it.
  public async Task<bool> ReleaseModFolder(
      string folder, CancellationToken cancellationToken = default) {
    if (!IsFolderName(folder)) {
      return false;
    }

    using WorkspaceMutex? mutex =
        await BeginOperation(new OperationOptions(CancellationToken: cancellationToken));
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    if (await _lockStore.Load(root) is not { } lockFile) {
      return true;
    }

    if (!OfThisEngine(lockFile)) {
      return false;
    }

    if (WithoutLocalModOwner(lockFile, folder, DetermineEnvironment(lockFile)) is not { } next) {
      return false;
    }

    if (!ReferenceEquals(next, lockFile)) {
      cancellationToken.ThrowIfCancellationRequested();
      await _lockStore.Save(root, next);
      // The archive of the dropped package is no longer recorded (prot/lip-workspace.7.scd,
      // "Content packages").
      foreach (Exception error in _localContent.Prune(root, next)) {
        await _ui.PrintWarning(error.Message);
      }
    }

    return true;
  }

  /// Whether a state file, if any, is that of the side and platform of the engine.
  private bool OfThisEngine(LockFile? lockFile) =>
      lockFile is null
      || (lockFile.Side == _side.ToSpecString() && lockFile.Platform == _engine.Platform);

  private static bool IsFolderName(string folder) =>
      folder is { Length: > 0 } and not ("." or "..")
      && folder.IndexOfAny(['/', '\\', '\0']) < 0;

  /// The lock without the content package of the mod that owns the files below mods/folder/:
  /// the lock itself when no package owns any; null when they are owned by more than one, or by
  /// a package that is not the explicitly installed content package of a local mod, from a local
  /// path, with one asset of type mcmod, no dependencies, hooks, preserve or purge, and no file
  /// elsewhere, that no other package depends on.
  private static LockFile? WithoutLocalModOwner(
      LockFile lockFile, string folder, LipEnvironment environment) {
    string prefix = $"mods/{folder}/";
    LockedPackage? owner = null;
    foreach (LockedPackage package in lockFile.Packages) {
      if (package.Files.Any(f => f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) {
        if (owner is not null) {
          return null;
        }

        owner = package;
      }
    }

    if (owner is null) {
      return lockFile;
    }

    if (!owner.Explicit || owner.Variant != ""
        || !owner.Id.StartsWith(
            $"{InternalPackages.Domain}/mcmod/", StringComparison.OrdinalIgnoreCase)
        || !Ref.TryParse(owner.Ref, allowFile: true, out Ref? source, out _)
        || source.Kind != RefKind.File
        || !owner.Files.All(f => f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) {
      return null;
    }

    PackageEntry entry;
    try {
      entry = McmodInstaller.LockedEntry(owner, environment);
    }
    catch (Exception ex) when (ex is McmodInstallException or FormatException) {
      return null;
    }

    if (entry.Modpack || entry.Dependencies.Count > 0 || entry.Assets.Count != 1
        || entry.Assets[0].Type != AssetType.Mcmod
        || entry.Hooks is not {
          PreInstall.Count: 0, PostInstall.Count: 0, PreUninstall.Count: 0,
          PostUninstall.Count: 0
        }
        || entry.PreserveFiles.Count > 0 || entry.RemoveFiles.Count > 0) {
      return null;
    }

    foreach (LockedPackage other in lockFile.Packages.Where(p => p != owner)) {
      try {
        if (McmodInstaller.LockedEntry(other, environment).Dependencies.Any(
            d => d.Source.Kind == RefKind.Spec
                && PackageNames.AreEqual(d.Source.Target, owner.Id))) {
          return null;
        }
      }
      catch (Exception ex) when (ex is McmodInstallException or FormatException) {
        return null;
      }
    }

    return lockFile with { Packages = [.. lockFile.Packages.Where(p => p != owner)] };
  }

  /// Installs the content package of a local mod, a directory or a ZIP file whose root has a
  /// mod manifest (prot/lip-package.7.scd, "Content packages"), by the package argument of its
  /// archive in .lip/local (prot/lip-workspace.7.scd, "Content packages"): its package file has
  /// its entry for the environment of the workspace, and an installed content package of the
  /// same mod is replaced when it differs in version. Returns the identity of the package.
  /// A relative path is relative to the workspace root. Throws ArchiveUnavailableException,
  /// changing nothing, when path is no local mod (a LeviMC package is installed by its path),
  /// and fails as the installation fails.
  public async Task<string> ImportLocalMod(
      string path, OperationOptions options) {
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    LipEnvironment environment = DetermineEnvironment(await _lockStore.Load(root));
    (LocalContentPackage package, _, byte[] archive) = await LocalContent.ReadPath(
        _fs, _fs.Path.GetFullPath(path, root), environment, AssetType.Mcmod);
    options.CancellationToken.ThrowIfCancellationRequested();
    // Kept before the operation, which changes the workspace (prot/lip-workspace.7.scd, "Content
    // packages"); an archive that no installed package has as its source is deleted by the next
    // operation.
    string stored = StoreLocal(root, archive);
    await Install([stored], options);
    return package.Id;
  }

  /// Uninstalls the content package of a local mod (ImportLocalMod) by its identity. Throws
  /// LipException (ERR_PKG_INVALID_ARGUMENT), changing nothing, when identity is not that of
  /// the content package of a mod (levimc.internal/mcmod/&lt;mod name&gt;), and fails as the
  /// uninstallation fails, such as when it is not installed.
  public async Task ReleaseLocalMod(string identity, OperationOptions options) {
    if (InternalPackages.ContentType(identity) != AssetType.Mcmod) {
      throw new LipException(ErrorCodes.PkgInvalidArgument,
          $"'{identity}' is not the identity of the content package of a mod"
          + $" ({InternalPackages.Prefix}mcmod/<mod name>).");
    }

    await Uninstall([identity], options);
  }

  /// Keeps the archive of a content package in .lip/local of the workspace at root
  /// (prot/lip-sdk.3.scd, "Local content"), unless it is there, and returns its absolute path.
  /// Throws LipException when it cannot be written.
  internal string StoreLocal(string root, byte[] archive) {
    try {
      return _localContent.Store(root, archive).LocalPath;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      throw WorkspaceErrors.Wrap(ex,
          $"Cannot keep the archive of a content package in '{_localContent.Directory(root)}'.");
    }
  }
}
