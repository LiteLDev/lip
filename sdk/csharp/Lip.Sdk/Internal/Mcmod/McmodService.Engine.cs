using System.Runtime.CompilerServices;
using Lip.Sdk.Internal.Engine;
using Lip.Sdk.Internal.Mcmod.Install;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk.Internal.Mcmod;

/// The operations of the engine beside install, uninstall, update and list (protocol/lip-sdk.3.scd,
/// "engine"): plan, recover, hasJournal, adopt, and ReleaseLocalOwner.
internal partial class McmodService {
  /// The changes that the dry run of Plan would make, in the flow of Plan only.
  private readonly AsyncLocal<StrongBox<IReadOnlyList<PlannedPackage>?>?> _planned = new();

  /// Runs Install (or, with update, Update) of packages as a dry run, and returns what it would
  /// do (step 3 of protocol/lip-workspace.7.scd, "Carrying out an operation"), so that an application
  /// can check it before it runs it: the game it installs, first, then the packages it
  /// uninstalls, those it installs or replaces in installation order, and those of which only
  /// whether they are explicitly installed changes. Obtains and validates no asset
  /// (protocol/lip-sdk.3.scd, "Planning").
  public async Task<IReadOnlyList<PlannedPackage>> Plan(
      bool update, IReadOnlyList<string> packages, McmodOperationOptions options) {
    StrongBox<IReadOnlyList<PlannedPackage>?> planned = new();
    _planned.Value = planned;
    try {
      McmodOperationOptions dryRun = options with { DryRun = true };
      _ = update ? await Update(packages, dryRun) : await Install(packages, dryRun);
    }
    finally {
      _planned.Value = null;
    }

    return planned.Value ?? [];
  }

  /// The changes of an operation (Plan): the game it installs, the packages it uninstalls, then
  /// those it installs or replaces, then those whose explicit installation alone changes.
  private static List<PlannedPackage> Planned(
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
    HashSet<string> reinstalled = [.. installed.Select(c => Fold(c.Package.Identity))];
    bool Reinstalled(string identity) => reinstalled.Contains(Fold(identity));
    foreach (UninstallChange change in changes.OfType<UninstallChange>()) {
      if (!VirtualGame.Is(change.Package.Id) && !Reinstalled(change.Package.Identity)) {
        planned.Add(new PlannedPackage(change.Package.Identity, change.Package.Version,
            PlannedActions.Uninstall, RecordedFromToothJson(workspace, change.Package)));
      }
    }

    foreach (Candidate candidate in installed) {
      planned.Add(new PlannedPackage(
          candidate.Package.Identity,
          candidate.Package.Version.ToString(),
          workspace.Index.Find(candidate.Package.Identity) is not null
              ? PlannedActions.Replace
              : PlannedActions.Install,
          ReadFrom(candidate) ?? false));
    }

    // A package installed again already shows its new explicit installation.
    foreach (LockedPackage package in final.Packages) {
      if (!VirtualGame.Is(package.Id) && !Reinstalled(package.Identity)
          && workspace.Index.Find(package.Identity) is { } before
          && (before.Explicit != package.Explicit
              || (!string.Equals(before.Ref, package.Ref, StringComparison.Ordinal)
                  && package.Ref.Contains('@', StringComparison.Ordinal)))) {
        planned.Add(new PlannedPackage(package.Identity, package.Version, PlannedActions.Mark,
            RecordedFromToothJson(workspace, before)));
      }
    }

    return planned;
  }

  /// Whether an installed package was read from a tooth.json: as its manifest records it, or,
  /// with role variants, as its archive told when the operation had to read it
  /// (protocol/lip-workspace.7.scd, "Role variants", rule 4); false when nothing tells. No archive
  /// is read for this alone.
  private static bool RecordedFromToothJson(Workspace workspace, LockedPackage package) =>
      RoleVariants.Recorded(package.Manifest) is var recorded and not PackageOrigin.Unknown
          ? recorded == PackageOrigin.ToothJson
          : workspace.Origins?.GetValueOrDefault(Fold(package.Identity))?.Known
              == PackageOrigin.ToothJson;

  /// Whether an interrupted operation left its journal in the workspace, which the next
  /// operation finishes or undoes first (protocol/lip-workspace.7.scd, "Carrying out an
  /// operation").
  public bool HasJournal() =>
      _fs.File.Exists(JournalPath(_fs.Path.GetFullPath(_workspaceRoot())));

  /// Takes the workspace lock and finishes or undoes what an interrupted operation left in the
  /// journal, as every operation does first. Returns whether there was such an operation.
  public async Task<bool> Recover(CancellationToken cancellationToken = default) {
    bool hasJournal = HasJournal();
    using WorkspaceMutex? mutex =
        await BeginOperation(new McmodOperationOptions(CancellationToken: cancellationToken));
    return hasJournal;
  }

  /// Adopts the content of the workspace that no package owns (protocol/lip-workspace.7.scd,
  /// "Adoption"), delegating discovery to IAssetHandler.ScanUnownedAsync, and writes the
  /// state file when it adopted something. Returns the identities of the packages adopted.
  public async Task<IReadOnlyList<string>> Adopt(CancellationToken cancellationToken = default) {
    using WorkspaceMutex? mutex =
        await BeginOperation(new McmodOperationOptions(CancellationToken: cancellationToken));
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    LockFile? recorded = await _lockStore.Load(root);
    LipEnvironment environment = DetermineEnvironment(recorded);
    LockFile lockFile = recorded ?? new LockFile {
      Side = environment.Side.ToSpecString(),
      Platform = environment.Platform,
      Packages = [],
    };
    LockFile adopted = await Adopt(root, lockFile, environment, cancellationToken);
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

  /// Drops the state record of a droppable locally-sourced package owning files under pathPrefix
  /// without touching any workspace file outside .lip (protocol/lip-sdk.3.scd, "Local package
  /// ownership").
  public async Task<bool> ReleaseLocalOwner(
      string pathPrefix, CancellationToken cancellationToken = default) {
    if (!TryNormalizePathPrefix(pathPrefix, out string prefix)) {
      return false;
    }

    using WorkspaceMutex? mutex =
        await BeginOperation(new McmodOperationOptions(CancellationToken: cancellationToken));
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    if (await _lockStore.Load(root) is not { } lockFile) {
      return true;
    }

    if (!OfThisEngine(lockFile)) {
      return false;
    }

    LipEnvironment environment = DetermineEnvironment(lockFile);
    WorkspacePaths paths = WorkspacePaths.For(environment, _profile.ProtectedDirs);
    if (paths.IsLipPath(prefix)) {
      return false;
    }

    if (WithoutDroppableLocalOwner(lockFile, prefix, environment, paths) is not { } next) {
      return false;
    }

    if (!ReferenceEquals(next, lockFile)) {
      cancellationToken.ThrowIfCancellationRequested();
      await _lockStore.Save(root, next);
      foreach (Exception error in _localContent.Prune(root, next)) {
        await _ui.PrintWarning(error.Message);
      }
    }

    return true;
  }

  /// Whether a state file, if any, is that of the side and platform of the engine.
  private bool OfThisEngine(LockFile? lockFile) =>
      lockFile is null
      || (lockFile.Side == _side.ToSpecString() && lockFile.Platform == _profile.Platform);

  /// Validates and normalizes pathPrefix (protocol/lip-sdk.3.scd, "Local package ownership"):
  /// non-empty, relative, without '..', '\' or U+0000, not targeting .lip, and normalized with a
  /// trailing '/'.
  private static bool TryNormalizePathPrefix(string? pathPrefix, out string normalized) {
    normalized = "";
    if (string.IsNullOrEmpty(pathPrefix)
        || pathPrefix.IndexOfAny(['\\', '\0']) >= 0
        || pathPrefix.StartsWith('/')
        || (pathPrefix.Length >= 2 && char.IsAsciiLetter(pathPrefix[0]) && pathPrefix[1] == ':')) {
      return false;
    }

    string trimmed = pathPrefix.TrimEnd('/');
    if (trimmed.Length == 0) {
      return false;
    }

    string[] segments = trimmed.Split('/');
    foreach (string seg in segments) {
      if (seg is "" or "." or "..") {
        return false;
      }
    }

    if (segments[0].Equals(LockStore.LipDirectory, StringComparison.OrdinalIgnoreCase)) {
      return false;
    }

    normalized = trimmed + "/";
    return true;
  }

  /// Returns lockFile without the single droppable local-file package owning files under prefix,
  /// lockFile itself when no package owns files under prefix, or null when multiple packages own
  /// files under prefix or the single owner is not droppable (protocol/lip-sdk.3.scd, "Local package
  /// ownership").
  private static LockFile? WithoutDroppableLocalOwner(
      LockFile lockFile, string prefix, LipEnvironment environment, WorkspacePaths paths) {
    static string NormFile(string f) =>
        string.Join('/', f.Replace('\\', '/').Split('/').Where(s => s != "."));

    LockedPackage? owner = null;
    foreach (LockedPackage package in lockFile.Packages) {
      if (package.Files.Any(f => paths.StartsWith(NormFile(f), prefix))) {
        if (owner is not null) {
          return null;
        }

        owner = package;
      }
    }

    if (owner is null) {
      return lockFile;
    }

    if (!owner.Explicit
        || !Ref.TryParse(owner.Ref, allowFile: true, out Ref? source, out _)
        || source.Kind != RefKind.File
        || !owner.Files.All(f => paths.StartsWith(NormFile(f), prefix))) {
      return null;
    }

    PackageEntry entry;
    try {
      entry = McmodInstaller.LockedEntry(owner, environment);
    }
    catch (Exception ex) when (ex is McmodInstallException or FormatException) {
      return null;
    }

    if (entry.Dependencies.Count > 0
        || entry.Hooks is not {
          PreInstall.Count: 0, PostInstall.Count: 0, PreUninstall.Count: 0,
          PostUninstall.Count: 0
        }
        || entry.PreserveFiles.Count > 0
        || entry.RemoveFiles.Count > 0) {
      return null;
    }

    foreach (LockedPackage other in lockFile.Packages.Where(p => p != owner)) {
      if (VirtualGame.Is(other.Id)) {
        continue;
      }

      try {
        if (McmodInstaller.LockedEntry(other, environment).Dependencies.Any(
            d => d.Source.Kind == RefKind.Spec
                && SameIdentity(Package.GetIdentity(d.Source.Target, d.Source.Variant), owner.Identity))) {
          return null;
        }
      }
      catch (Exception ex) when (ex is McmodInstallException or FormatException) {
        return null;
      }
    }

    return lockFile with { Packages = [.. lockFile.Packages.Where(p => p != owner)] };
  }

  /// Keeps the archive of a content package in .lip/local of the workspace at root
  /// (protocol/lip-sdk.3.scd, "Local content"), unless it is there, and returns its absolute path.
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
