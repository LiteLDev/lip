using System.Globalization;
using System.IO.Abstractions;
using System.Text.Json;
using Lip.Sdk.Internal.Engine;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod.Compat;
using Lip.Sdk.Internal.Mcmod.Install;
using Lip.Sdk.Internal.Mcmod.Lock;
using Lip.Sdk.Internal.Mcmod.Resolution;
using Lip.Sdk.Internal.Storage;
using Semver;

namespace Lip.Sdk.Internal.Mcmod;

/// Options shared by the workspace operations. Cancelling the token stops an operation; one that
/// has started changing the workspace undoes its changes first. AcceptEula: the user accepts the
/// license of the game (protocol/lip-setup.1.scd, "The license"), so a setup does not ask for it.
/// Confirmed: the user confirmed the plan of the operation, as its dry run showed it (the
/// interface, protocol/lip-tui.1.scd), so no hook command needs a confirmation. IgnoreScripts: the operation runs no hook command, by --no-hooks or run_hooks = false; AssumeYes:
/// -y, so that lip runs the hook commands that need a confirmation without asking
/// (protocol/lip-workspace.7.scd, "Confirming hook commands"). NoDependencies: install only the
/// packages requested, and uninstall only the packages named, without solving their
/// dependencies, which may leave a workspace whose packages miss dependencies.
internal record McmodOperationOptions(
    bool DryRun = false,
    CancellationToken CancellationToken = default,
    bool AcceptEula = false,
    bool Confirmed = false,
    bool IgnoreScripts = false,
    bool AssumeYes = false,
    bool NoDependencies = false);

/// What a workspace operation changed, or, as a dry run, would change. Changes: whether it is
/// anything at all: a package installed or uninstalled, with the directories and the files
/// that takes, or the state file alone. OnlyStateFile: whether it is the state file alone, such
/// as its first writing, an installed package marked otherwise, or another source recorded.
/// OnlySources: whether it is, in the state file, nothing but the sources recorded for
/// installed packages, or the order they are listed in: every package stays at its version,
/// with its files, and explicitly installed or not as it is, as when a package is requested
/// by another source that gives the same package.
internal sealed record OperationResult(
    bool Changes, bool OnlyStateFile = false, bool OnlySources = false) {
  /// The packages that a setup leaves out and so uninstalls, or would (protocol/lip-setup.1.scd,
  /// "Setting up"); null when it leaves out none, or the operation is no setup.
  public LeftOutPackages? LeftOut { get; init; }

  /// Nothing changed, or would.
  public static OperationResult Unchanged { get; } = new(false);

  /// Packages changed, or would.
  public static OperationResult Changed { get; } = new(true);
}

/// The left out packages of a setup (protocol/lip-setup.1.scd, "Setting up"): the setup, as "the game
/// V with LeviLamina W" or "the game V without a loader"; each package as "name version"; and
/// the name of each, as lip uninstall takes it.
internal sealed record LeftOutPackages(
    string Setup,
    IReadOnlyList<string> Packages,
    IReadOnlyList<string> Names,
    IReadOnlyList<string>? Identities = null);

/// A workspace as lip run reads it (McmodService.ReadForRun): its absolute root, its state file,
/// null when it has none, and its environment.
internal sealed record RunWorkspace(string Root, LockFile? Lock, LipEnvironment Environment);

/// The workspace operations: install, uninstall, update and list (protocol/lip-workspace.7.scd,
/// protocol/lip.1.scd).
///
/// Every operation loads the state file (or the one protocol/lip-compatibility.7.scd,
/// "tooth_lock.json" derives from a tooth_lock.json), determines the environment, computes the new
/// package set with the graph solver, then uninstalls what leaves the set (in reverse installation
/// order) and installs what enters it (in installation order). Updating a package uninstalls the
/// old package and installs the new one.
///
/// Operations are all or nothing (protocol/lip-workspace.7.scd, "Atomicity"). An operation first plans
/// every uninstall and install against a view of the workspace as the earlier steps leave it,
/// checking everything and fetching every archive and asset; a failure then changes nothing. It
/// then applies the plans through one WorkspaceTransaction, journaled next to the state file in
/// .lip, and writes the state file last; a failure (or cancellation) undoes every change and leaves
/// the state file as it was. An operation other than a dry run holds the workspace's WorkspaceMutex
/// throughout, and first finishes or undoes what an interrupted operation left in the journal
/// (protocol/lip-workspace.7.scd, "Carrying out an operation").
///
/// Installed packages are pinned: they enter the solver as they are, rebuilt from the workspace
/// file (with the package file it records) without network access, and their archives (the commit
/// it records for a remote repository, otherwise what their source names now) and assets are
/// opened only when needed. A candidate the solver resolves with the identity, version and commit
/// of an installed package is that installed package, which is not replaced. If the request
/// cannot be satisfied with every installed package pinned, it is solved again with only the
/// explicitly installed packages pinned, so that
/// dependencies may change version; their installed versions are tried first. An installed
/// package satisfies a dependency on its repository without that repository being read
/// (protocol/lip-workspace.7.scd, "Valid states", "Installed packages"), and an uninstall decides
/// from the recorded dependencies alone while they are satisfied. An update solves
/// so from the start, so that the dependency packages give way to the newest versions of the
/// requested packages. Packages that no explicitly installed package needs any more are removed.
///
/// Before an operation that runs hook commands starts to change the workspace, systemPreparer
/// prepares the system for the platform
/// (protocol/lip-workspace.7.scd, "System dependencies"); without it, nothing is prepared.
/// downloadServerBuilds downloads the builds list of the server (protocol/lip-package.7.scd, "The
/// server"); without it, from its URL. resolverCache is what the resolvers of the service share
/// with those of the other services of its session (PublicApi.OperationSession); without it,
/// every operation resolves anew. readCurseForge reads a URL of the CurseForge API
/// (protocol/lip-package.7.scd, "CurseForge"); without it, with CurseForge.ApiKey.
/// readLoaderSupport reads the file of LeviLamina in the catalogue (protocol/lip-catalog.7.scd,
/// "Compatibility of the server"), which tells the versions of LeviLamina for a game, and throws
/// Catalog.CatalogUnavailableException when it cannot be read; without it, with a
/// Catalog.ModCatalogClient that keeps nothing on disk.
///
/// gameProvider is the host that installs the game (protocol/lip-package.7.scd, "The game"): the
/// game that it reports satisfies the virtual dependencies, and an operation that installs the
/// game, or changes its version, asks it to install the game before its transaction, once
/// confirmer lets it (IConfirmer.ConfirmGameAsync); the state file records the game as its
/// "game". No operation removes the game. Without a game provider, the state file alone says
/// which game is installed; without it or without confirmer, an operation that would change the
/// game fails before anything changes, with GameVersionUnsupportedException.
internal partial class McmodService(
    IFileSystem fileSystem,
    IUserInteraction userInteraction,
    LockStore lockStore,
    IArchiveProvider archiveProvider,
    IPackageArchiveReader archiveReader,
    McmodInstaller installer,
    Func<string>? workspaceRoot = null,
    Func<Task<string>>? downloadServerBuilds = null,
    ResolverCache? resolverCache = null,
    Func<CancellationToken, Task<LoaderSupport>>? readLoaderSupport = null,
    IGameProvider? gameProvider = null,
    IConfirmer? confirmer = null,
    HostProfile? profile = null,
    IAssetHandler? assetHandler = null,
    ISourceProvider? sourceProvider = null) {
  /// The state file as the user sees it from the workspace root.
  private const string WorkspaceFile = LockStore.LipDirectory + "/" + LockStore.FileName;

  private readonly IFileSystem _fs = fileSystem;
  private readonly IUserInteraction _messages = userInteraction;
  private IUserInteraction? _shown;

  private IUserInteraction _ui => _profile.Concurrent
      ? _shown ??= new PreparingInteraction(_messages, () => _preparing)
      : _messages;
  private readonly LockStore _lockStore = lockStore;
  private readonly IArchiveProvider _archiveProvider = archiveProvider;
  private readonly IPackageArchiveReader _archiveReader = archiveReader;
  private readonly McmodInstaller _installer = installer;
  private readonly Func<string> _workspaceRoot =
      workspaceRoot ?? fileSystem.Directory.GetCurrentDirectory;
  private readonly LocalContentStore _localContent = new(fileSystem);
  private readonly Func<Task<string>>? _downloadServerBuilds = downloadServerBuilds;
  private readonly ResolverCache? _resolverCache = resolverCache;
  private readonly Func<CancellationToken, Task<LoaderSupport>> _readLoaderSupport =
      readLoaderSupport ?? (ct => LoaderSupport.ReadAsync(cancellationToken: ct));
  private readonly IGameProvider? _gameProvider = gameProvider;
  private readonly IConfirmer? _confirmer = confirmer;
  private readonly HostProfile _profile = profile ?? HostProfile.Server;
  private readonly McmodSide _side = SideOf(profile ?? HostProfile.Server);
  private readonly IAssetHandler? _assetHandler = assetHandler;
  private readonly ISourceProvider? _sourceProvider = sourceProvider;

  /// The side of an engine. Throws LipException (ERR_PKG_INVALID_ARGUMENT) when it is neither
  /// "server" nor "client".
  internal static McmodSide SideOf(HostProfile options) =>
      McmodSideExtensions.TryParse(options.Side, out McmodSide side)
          ? side
          : throw new LipException(ErrorCodes.PkgInvalidArgument,
              $"The side of a workspace is \"server\" or \"client\", not \"{options.Side}\".");

  public Task<OperationResult> Install(
      IReadOnlyList<string> packages, McmodOperationOptions options) =>
      Prepared(options, () => InstallCore(packages, options));

  private async Task<OperationResult> InstallCore(
      IReadOnlyList<string> packages, McmodOperationOptions options) {
    RecordedManifests.Begin();
    using WorkspaceMutex? mutex = await BeginOperation(options);
    Workspace workspace = await OpenWorkspace(options);
    List<(string Argument, PackageRequest Request)> requests = ParseRequests(packages);
    // The game is no package (protocol/lip-install.1.scd, "The game and the loader").
    foreach ((string argument, PackageRequest request) in requests) {
      if (VirtualGame.Is(request.Ref)) {
        throw new LipException(
            ErrorCodes.PkgInvalidArgument,
            $"Cannot install '{argument}': it names the game {VirtualGame.Id}, which is not a"
            + " package and must be set up through a workspace setup operation.");
      }
    }

    requests = LocalInstallRequests(workspace, requests);
    bool hasGame = GameSetup.Game(workspace.Lock) is not null;
    if (options.NoDependencies) {
      if (!hasGame) {
        throw NoGame(requests);
      }

      List<Candidate> requestedAlone = await RequestedCandidates(workspace, requests);
      List<string> replacedRolesAlone = await RoleRecordsReplacedBy(workspace, requestedAlone);
      // The installed packages that the requested ones replace in place are no longer explicitly
      // installed, and uninstalled unless another installed package needs them
      // (protocol/lip-workspace.7.scd, "Role variants", rule 3).
      List<LockedPackage> replacedAlone = [
        .. workspace.Lock.Packages.Where(p => replacedRolesAlone.Any(r => SameIdentity(r, p.Identity))),
      ];
      // A package read from a tooth.json that needs a role variant has its dependency satisfied
      // by the package that replaces it (rule 1).
      List<LockedPackage> stillNeeded = [];
      foreach (LockedPackage replaced in replacedAlone) {
        foreach (LockedPackage dependent in workspace.Lock.Packages.Except(replacedAlone)) {
          Ref? need = Needs(dependent, workspace.Lock).FirstOrDefault(n => SameIdentity(
              Package.GetIdentity(n.Target, n.Variant), replaced.Identity));
          if (need is not null && !(RoleVariants.IsRole(need.Variant)
              && await OriginOf(workspace, dependent) == PackageOrigin.ToothJson)) {
            stillNeeded.Add(replaced);
            break;
          }
        }
      }
      ChangeSet alone = await WithoutDependencies(
          workspace, requestedAlone, [.. replacedAlone.Except(stillNeeded)],
          unmarked: [.. stillNeeded.Select(p => p.Identity)]);
      return await Execute(workspace, options, alone);
    }

    // A pack makes the install a setup (protocol/lip-install.1.scd, "Setting up").
    List<PackDeclaration> packs = [];
    using (ReadAhead(workspace, requests.Select(r => r.Request))) {
      foreach ((string argument, PackageRequest request) in requests) {
        Candidate candidate = await FirstCandidate(workspace, argument, request);
        if (GameSetup.PackDependency(candidate) is { } serverDep) {
          packs.Add(new PackDeclaration(
              argument, candidate, serverDep, GameSetup.LoaderDependency(candidate)));
        }
      }
    }

    if (packs.Count > 1) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"The arguments '{packs[0].Argument}' and '{packs[1].Argument}' are both packs, each"
          + " for its own game, and a workspace has one game. Install one of them.");
    }

    if (packs.Count == 1) {
      McmodSetupRequest setup = await SetupFromPack(workspace, packs[0]);
      return await SetUp(workspace, setup, requests, options);
    }

    // Without a game, lip install installs only a pack (protocol/lip-install.1.scd, "The game and
    // the loader").
    if (!hasGame) {
      throw NoGame(requests);
    }

    (List<Candidate> candidates, Dictionary<string, Candidate> requested, List<string> unpinned) =
        await InstallRequests(workspace, requests);
    // The installed packages that the requested ones replace in place are no longer explicitly
    // installed, and chosen again (protocol/lip-workspace.7.scd, "Role variants", rule 3).
    List<string> replacedRoles = await RoleRecordsReplacedBy(workspace, candidates);

    SetPlan plan;
    try {
      plan = await MakePlan(
          workspace,
          await PinnedToReplacing(workspace, [.. requests.Select(r => r.Request)], candidates),
          unpinned: [.. unpinned, .. replacedRoles],
          explicitIdentities: [
            .. ExplicitIdentities(workspace.Lock)
                .Where(e => !replacedRoles.Any(r => SameIdentity(r, e))),
          ],
          pinnedAs: requested,
          keep: GameAndLoader(workspace));
    }
    catch (DependencyResolutionException ex) {
      throw WithGameHint(workspace, ex, "installing");
    }

    CheckGameAndLoader(workspace, packages, plan);
    return await Execute(workspace, options, await Changes(workspace, options, plan));
  }

  /// The failure of lip install in a workspace without a game when no package argument is a pack
  /// (protocol/lip-install.1.scd, "The game and the loader").
  private static LipException NoGame(List<(string Argument, PackageRequest Request)> requests) =>
      new(
          ErrorCodes.PkgGameVersionUnsupported,
          $"Cannot install {string.Join(' ', requests.Select(r => $"'{r.Argument}'"))}: this"
          + " workspace has no game yet, and installation sets up the game only for a modpack."
          + " Set up the game first, or install a modpack.");

  /// The candidates of the package arguments of lip install, failing when one is already
  /// explicitly installed; by folded identity, the installed dependency package each one that
  /// satisfies its request is pinned as; and the identities of those that do not, which are
  /// chosen again (protocol/lip-install.1.scd).
  private async Task<(List<Candidate>, Dictionary<string, Candidate>, List<string>)>
      InstallRequests(
          Workspace workspace, List<(string Argument, PackageRequest Request)> requests) {
    List<Candidate> candidates = await RequestedCandidates(workspace, requests);
    List<string> unpinned = [];
    for (int i = 0; i < candidates.Count; i++) {
      string identity = candidates[i].Package.Identity;
      if (workspace.Lock.Packages.FirstOrDefault(
          p => p.Explicit && SameIdentity(p.Identity, identity)) is { } installed) {
        // A content package installed again is replaced by the one requested when that differs
        // in version (protocol/lip-workspace.7.scd, "Content packages").
        if (InternalPackages.IsContent(installed.Id)) {
          RunTrace.Write("workspace", $"'{requests[i].Argument}' is the installed content package"
              + $" {identity}, which it replaces when it differs in version");
          unpinned.Add(identity);
          continue;
        }

        if (VirtualGame.Is(installed.Id)
            || GameSetup.IsLoaderRepository(installed.Id)) {
          throw new LipException(
              ErrorCodes.PkgAlreadyInstalled,
              $"Cannot install '{requests[i].Argument}': '{identity}' is already installed"
              + $" (version {installed.Version}) as the game or the loader of the workspace.");
        }

        throw new LipException(
            ErrorCodes.PkgAlreadyInstalled,
            $"Cannot install '{requests[i].Argument}': package '{identity}' is already explicitly"
            + $" installed (version {installed.Version}).");
      }
    }

    // A requested dependency package keeps its version when it satisfies its request
    // (protocol/lip-install.1.scd), recording the source of the request when it is one of the
    // request's candidates; otherwise it is chosen again.
    Dictionary<string, Candidate> requested = new(StringComparer.Ordinal);
    for (int i = 0; i < candidates.Count; i++) {
      string identity = candidates[i].Package.Identity;
      if (unpinned.Any(u => SameIdentity(u, identity))
          || workspace.Lock.Packages.FirstOrDefault(
              p => SameIdentity(p.Identity, identity)) is not { } dependency) {
        continue;
      }

      Candidate installed = PinnedCandidate(workspace, dependency);
      if (await workspace.Solver.RequestCandidate(
          requests[i].Request, installed, workspace.Environment) is { } satisfier) {
        requested[Fold(identity)] = installed with { Source = satisfier.Source };
      } else {
        unpinned.Add(identity);
      }
    }

    return (candidates, requested, unpinned);
  }

  public async Task<OperationResult> Uninstall(
      IReadOnlyList<string> packages, McmodOperationOptions options) {
    RecordedManifests.Begin();
    using WorkspaceMutex? mutex = await BeginOperation(options);
    Workspace workspace = await OpenWorkspace(options, uninstall: true);

    List<LockedPackage> targets = [];
    HashSet<string> removed = [];
    foreach (string package in packages) {
      List<LockedPackage> matched = MatchInstalled(workspace, package);
      if (matched.Count == 0) {
        throw new LipException(
            ErrorCodes.PkgNotInstalled,
            $"Package '{package}' is not installed in this workspace, so it cannot be"
            + " uninstalled.");
      }

      RunTrace.Write("workspace", $"'{package}' matches the installed packages "
          + string.Join(", ", matched.Select(p => $"{p.Identity}@{p.Version}")));
      // The game is not a package: no operation removes it (protocol/lip-package.7.scd, "The game").
      if (matched.Any(p => VirtualGame.Is(p.Id))) {
        throw new LipException(
            ErrorCodes.PkgNotInstalled,
            $"'{package}' is the game {VirtualGame.Id}, which is not a package: lip uninstall"
            + " leaves the game, its files and its record as they are.");
      }

      if (!options.NoDependencies
          && matched.FirstOrDefault(p => !p.Explicit) is { } dependency) {
        throw new LipException(
            ErrorCodes.PkgNotInstalled,
            $"Package '{InternalPackages.Display(dependency.Identity)}' was installed as a"
            + " dependency of other packages, not"
            + " requested by you, so lip uninstalls it by itself once no package needs it.");
      }

      targets.AddRange(matched.Where(p => removed.Add(Fold(p.Identity))));
    }

    if (options.NoDependencies) {
      return await Execute(workspace, options, await WithoutDependencies(workspace, [], targets));
    }

    List<string> explicitIdentities = [
      .. ExplicitIdentities(workspace.Lock).Where(i => !removed.Contains(Fold(i))),
    ];
    SetPlan plan = await KeptByUninstall(workspace, [.. explicitIdentities.Select(Fold)])
        ?? await MakePlan(workspace, [], unpinned: [], explicitIdentities: explicitIdentities);

    foreach (Candidate kept in plan.Members.Where(c => removed.Contains(Fold(c.Package.Identity)))) {
      await _ui.PrintInfo(
          $"{PackageDisplay.Name(kept)} is still required by other packages; keeping it as a"
          + " dependency.");
    }

    return await Execute(workspace, options, await Changes(workspace, options, plan));
  }

  public Task<OperationResult> Update(
      IReadOnlyList<string> packages, McmodOperationOptions options) =>
      Prepared(options, () => UpdateCore(packages, options));

  private async Task<OperationResult> UpdateCore(
      IReadOnlyList<string> packages, McmodOperationOptions options) {
    RecordedManifests.Begin();
    using WorkspaceMutex? mutex = await BeginOperation(options);
    Workspace workspace = await OpenWorkspace(options);

    List<(string Argument, PackageRequest Request)> requests;
    // Without arguments, the identities of the packages kept as they are, which stay pinned even
    // when another request gives a package of their identity (protocol/lip-update.1.scd).
    List<string> keptAsIs = [];
    if (packages.Count == 0) {
      // Every explicitly installed package, requested again by its source: a remote repository
      // at its newest version, a branch at its head, a tag where it points now, a rev as it is,
      // a URL downloaded again and a local path with its current content.
      requests = [];
      foreach (LockedPackage package in workspace.Lock.Packages.Where(p => p.Explicit)) {
        // The game and the loader stay as they are (protocol/lip-update.1.scd).
        if (GameAndLoader(workspace).Any(i => SameIdentity(i, package.Identity))) {
          RunTrace.Write("workspace", $"Keeping {package.Identity}, the game or the loader");
          continue;
        }

        Ref source = ParseRecordedSource(package);
        if (source.Kind == RefKind.File && !_fs.File.Exists(source.LocalPath)
            && !_fs.Directory.Exists(source.LocalPath)) {
          await _ui.PrintWarning(
              $"Keeping package '{InternalPackages.Display(package.Identity)}' as it is:"
              + $" {source.LocalPath}, which it was"
              + " installed from, does not exist any more.");
          keptAsIs.Add(package.Identity);
          continue;
        }

        requests.Add((package.Identity, new PackageRequest(source, null)));
      }
    } else {
      requests = ParseRequests(packages);
      foreach ((string argument, PackageRequest request) in requests) {
        if (request.Ref.Kind == RefKind.Spec && (VirtualGame.Is(request.Ref.Target)
            || GameSetup.IsLoaderRepository(request.Ref.Target))) {
          throw new LipException(
              ErrorCodes.PkgInvalidArgument,
              $"Updating does not change the game or the loader of the workspace, and '{argument}'"
              + " names one of them.");
        }
      }
    }

    // A URL is downloaded again (protocol/lip-workspace.7.scd, "Operations" "Updating").
    foreach ((_, PackageRequest request) in requests) {
      if (request.Ref.Kind == RefKind.Url) {
        await _archiveProvider.Forget(request.Ref.Target);
      }
    }

    requests = LocalUpdateRequests(workspace, requests);
    List<Candidate> candidates = await RequestedCandidates(
        workspace, requests, allowSameIdentity: true);
    List<string> identities = [];
    List<PackageRequest> requested = [];
    // Without arguments, the identities of the packages whose source now gives a package of
    // another identity, which replaces them (protocol/lip-workspace.7.scd, "Operations" "Updating").
    List<string> replaced = [];
    for (int i = 0; i < candidates.Count; i++) {
      string identity = candidates[i].Package.Identity;
      if (packages.Count == 0) {
        if (!SameIdentity(requests[i].Argument, identity)) {
          replaced.Add(requests[i].Argument);
        }
      } else if (!workspace.Lock.Packages.Any(p => SameIdentity(p.Identity, identity))
          && (await RoleRecordsReplacedBy(workspace, [candidates[i]])).Count == 0) {
        throw new LipException(
            ErrorCodes.PkgNotInstalled,
            $"Cannot update '{requests[i].Argument}': package '{identity}' is not installed in"
            + " this workspace.");
      }

      // Every request goes to the solver, which fails when no one package satisfies all the
      // requests giving an identity (protocol/lip-workspace.7.scd, "Valid states").
      if (!identities.Any(other => SameIdentity(other, identity))
          && !keptAsIs.Any(kept => SameIdentity(kept, identity))) {
        identities.Add(identity);
      }

      requested.Add(requests[i].Request);
    }

    // A pack that needs another game or loader is updated by a setup (protocol/lip-update.1.scd,
    // "Updating a pack").
    List<PackDeclaration> packs = [];
    for (int i = 0; i < candidates.Count; i++) {
      if (GameSetup.PackDependency(candidates[i]) is { } serverDep) {
        PackageDependency? loaderDep = GameSetup.LoaderDependency(candidates[i]);
        if (GameSetup.PackNeedsSetup(workspace.Lock, serverDep, loaderDep)) {
          packs.Add(new PackDeclaration(
              requests[i].Argument, candidates[i], serverDep, loaderDep));
        }
      }
    }

    if (packs.Count > 1) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"The packs {string.Join(", ", packs.Select(p => PackageDisplay.NameAndVersion(p.Candidate)))}"
          + " each need another game or loader than the workspace has, and the game and loader"
          + " can be updated for only one pack at a time.");
    }

    if (packs.Count == 1) {
      RunTrace.Write("workspace", $"{PackageDisplay.NameAndVersion(packs[0].Candidate)} needs"
          + " another game or loader: updating it by a setup");
      McmodSetupRequest setup = await SetupFromPack(workspace, packs[0]);
      // The workspace had the game, whose license the user accepted (protocol/lip-update.1.scd,
      // "Updating a pack").
      return await SetUp(
          workspace, setup, requests, options with { AcceptEula = true },
          updated: [.. identities, .. replaced]);
    }

    // The installed packages that the requested ones replace in place (protocol/lip-workspace.7.scd,
    // "Role variants", rule 3).
    replaced.AddRange(await RoleRecordsReplacedBy(workspace, candidates));

    SetPlan plan;
    try {
      plan = await MakePlan(
          workspace,
          await PinnedToReplacing(workspace, requested, candidates),
          unpinned: [.. identities, .. replaced],
          explicitIdentities: [
            .. ExplicitIdentities(workspace.Lock)
                .Where(e => !replaced.Any(r => SameIdentity(r, e))),
          ],
          // A requested package gets its earliest candidate that Section 3 allows, so the
          // installed dependency packages keep their versions only where they fit it
          // (protocol/lip-workspace.7.scd, "Operations" "Updating", protocol/lip-update.1.scd).
          preferDependencyPackages: true,
          keep: GameAndLoader(workspace));
    }
    catch (DependencyResolutionException ex) {
      throw WithGameHint(workspace, ex, "updating");
    }

    CheckGameAndLoader(workspace, packages, plan);

    // The source a requested package is recorded with: an installed package that its recorded
    // source gives again is not replaced, so it keeps that source even when another request
    // gives the same package (protocol/lip-workspace.7.scd, "Operations"); but a request with a ref
    // that gives it wins, since only its own candidates satisfy it (protocol/lip-workspace.7.scd,
    // "Valid states").
    List<Candidate> members = [.. plan.Members];
    foreach (bool byRecordedSource in new[] { true, false }) {
      for (int i = 0; i < candidates.Count; i++) {
        Candidate candidate = candidates[i];
        int member = members.FindIndex(
            c => SameIdentity(c.Package.Identity, candidate.Package.Identity));
        if (member < 0 || !IsSameCandidate(candidate, members[member])) {
          continue;
        }

        LockedPackage? installed = workspace.Lock.Packages.FirstOrDefault(
            p => SameIdentity(p.Identity, candidate.Package.Identity));
        if (byRecordedSource
            ? installed is not null && installed.Ref == candidate.Source.ToString()
                && IsSamePackage(workspace.Lock, installed, candidate)
            : candidate.Source is { Kind: RefKind.Spec, GitRef: not null }) {
          // The planned package keeps its package file, which may be the installed one's.
          members[member] = members[member] with { Source = candidate.Source };
        }
      }
    }

    return await Execute(workspace, options, await Changes(
        workspace, options, plan with { Members = members }));
  }

  /// Updates every mod that the user installed, as the interface means it: lip update
  /// (protocol/lip-update.1.scd) with the package argument of each explicitly installed package
  /// but the game and the loader (McmodInstalledPackage.UpdateArgument), so that a mod installed at
  /// one version moves to the highest version that fits, which lip update without operands
  /// would keep. As that form does, a package whose source is a local path that no longer
  /// exists is kept as it is, and a warning says so.
  public async Task<OperationResult> UpdateMods(McmodOperationOptions options) {
    List<string> arguments = [];
    foreach (McmodInstalledPackage package in await List()) {
      if (!package.Explicit || package.IsGame || package.IsLoader) {
        continue;
      }

      if (package.Origin is { Kind: RefKind.File } source && !_fs.File.Exists(source.LocalPath)
          && !_fs.Directory.Exists(source.LocalPath)) {
        await _ui.PrintWarning(
            $"Keeping package '{package.DisplayName}' as it is: {source.LocalPath}, which it was"
            + " installed from, does not exist any more.");
        continue;
      }

      if (!arguments.Contains(package.UpdateArgument)) {
        arguments.Add(package.UpdateArgument);
      }
    }

    // Without arguments, lip update would be the form without operands.
    return arguments.Count == 0 ? OperationResult.Unchanged : await Update(arguments, options);
  }

  /// The packages of the state file (protocol/lip-list.1.scd). The state file derived from a
  /// tooth_lock.json is only read, for the environment a workspace operation would give it,
  /// without the commits it would record, which are not listed.
  public async Task<IReadOnlyList<McmodInstalledPackage>> List() {
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    LockFile? lockFile = await _lockStore.Load(root)
        ?? await ReadToothLock(root, DetermineEnvironment(null), resolveCommits: false);
    // The game is the one the host reports (protocol/lip-package.7.scd, "Dependency kinds").
    return lockFile is null
        ? []
        : Listed(await WithInstalledGame(root, lockFile, DetermineEnvironment(lockFile)));
  }

  /// The game of the workspace (protocol/lip-workspace.7.scd, "The game"): the one that the game
  /// provider of the host reports, as it reports it, also without a state file; without a game
  /// provider, the one that the state file records; null when it has none.
  public async Task<GameVersion?> Game(CancellationToken cancellationToken = default) {
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    if (_gameProvider is not null) {
      return await _gameProvider.InstalledAsync(root, cancellationToken);
    }

    LockFile? lockFile = await _lockStore.Load(root)
        ?? await ReadToothLock(root, DetermineEnvironment(null), resolveCommits: false);
    return lockFile is null ? null : GameOf(lockFile);
  }

  /// The packages of a state file, as List lists them.
  private static IReadOnlyList<McmodInstalledPackage> Listed(LockFile lockFile) => [
    .. lockFile.Packages
        .Select(p => new McmodInstalledPackage(p.Identity, p.Version, p.Explicit) {
          Variant = p.Variant,
          Source = p.Ref,
          Commit = p.Commit,
          Needs = Needs(p, lockFile),
          Id = p.Id,
          Name = InfoString(p.Manifest, "name"),
          Description = InfoString(p.Manifest, "description"),
          Logo = InfoString(p.Manifest, "logo"),
          Tags = InfoTags(p.Manifest),
          FromToothJson = RoleVariants.RecordsToothJson(p.Manifest),
          Files = [.. p.Files],
          AssetData = CloneAssetData(p.AssetData),
        }),
  ];

  /// A string member of the "info" of a package file (protocol/lip.toml.5.scd), or null.
  private static string? InfoString(JsonElement manifest, string member) =>
      manifest.ValueKind == JsonValueKind.Object
      && manifest.TryGetProperty("info", out JsonElement info)
      && info.ValueKind == JsonValueKind.Object
      && info.TryGetProperty(member, out JsonElement value)
      && value.ValueKind == JsonValueKind.String
          ? value.GetString()
          : null;

  /// The strings of "info.tags" of a package file, none when absent.
  private static IReadOnlyList<string> InfoTags(JsonElement manifest) =>
      manifest.ValueKind == JsonValueKind.Object
      && manifest.TryGetProperty("info", out JsonElement info)
      && info.ValueKind == JsonValueKind.Object
      && info.TryGetProperty("tags", out JsonElement tags)
      && tags.ValueKind == JsonValueKind.Array
          ? [
            .. tags.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String)
                .Select(t => t.GetString()!),
          ]
          : [];

  /// The sources of the dependencies of the entry of the installed package for the environment
  /// of the state file; none when the side, the package file or the entry cannot be read.
  private static IReadOnlyList<Ref> Needs(LockedPackage package, LockFile lockFile) {
    if (!McmodSideExtensions.TryParse(lockFile.Side, out McmodSide side)) {
      return [];
    }

    try {
      return [
        .. RecordedManifests.Parse(package.Manifest)
            .SelectEntry(package.Variant, new LipEnvironment(side, lockFile.Platform))
            ?.Dependencies.Select(d => d.Source) ?? [],
      ];
    }
    catch (PackageFormatException) {
      return [];
    }
  }

  /// Steps 2 and 3 of lip run (protocol/lip-run.1.scd): takes the workspace lock, recovers an
  /// interrupted operation, releases the lock, and returns the workspace root, its state file as
  /// the recovered operation leaves it, and its environment (protocol/lip.1.scd, "Environment"). lip
  /// runs the server itself, a program of the host.
  public async Task<RunWorkspace> ReadForRun() {
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    LockFile? lockFile;
    using (await BeginOperation(new McmodOperationOptions())) {
      // Read once a recovered operation is complete, as that operation leaves it.
      lockFile = await _lockStore.Load(root);
    }

    return new RunWorkspace(root, lockFile, DetermineEnvironment(lockFile));
  }

  /// The versions of a package id, as Resolve reads them (protocol/lip-package.7.scd,
  /// "Resolution"): those of the version tags of its repository; for the server, those that
  /// the builds list names; for CurseForge, those of the installable files of the project. Reads
  /// nothing else, and writes no file.
  public async Task<IReadOnlyList<SemVersion>> PackageVersions(string id) {
    if (VirtualGame.Is(id)) {
      BedrockServer server = await CreateResolver().Server();
      return server.Versions;
    }

    if (_sourceProvider is not null && _sourceProvider.HandlesLocation(id)) {
      LipEnvironment environment = DetermineEnvironment(null);
      return await CreateResolver().ProvidedVersions(id, "", environment);
    }

    // A content package is taken only from what is installed (protocol/lip-package.7.scd, "Content
    // packages").
    if (InternalPackages.IsContent(id)) {
      string root = _fs.Path.GetFullPath(_workspaceRoot());
      return [
        .. ((await _lockStore.Load(root))?.Packages ?? [])
            .Where(p => PackageNames.AreEqual(p.Id, id))
            .Select(p => SemVersion.TryParse(p.Version, SemVersionStyles.Strict, out SemVersion? v)
                ? v
                : null)
            .OfType<SemVersion>(),
      ];
    }

    return [.. (await _archiveProvider.ListVersions(id)).Select(v => v.Version)];
  }

  #region Planning

  private async Task<Workspace> OpenWorkspace(McmodOperationOptions options, bool uninstall = false) {
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    LockFile? recorded = await _lockStore.Load(root);
    LipEnvironment environment = DetermineEnvironment(recorded);
    recorded ??= await ReadToothLock(root, environment, resolveCommits: true);
    RunTrace.Write("workspace", $"Workspace {root}: "
        + (recorded is null
            ? "no state file yet"
            : $"{recorded.Packages.Count} installed packages, platform {recorded.Platform}")
        + $"; using the environment ({environment.Side.ToSpecString()},"
        + $" {environment.Platform})");
    // A workspace without a state file gets the environment of its first operation.
    LockFile lockFile = recorded ?? new LockFile {
      Side = environment.Side.ToSpecString(),
      Platform = environment.Platform,
      Packages = [],
    };
    LockFile stored = lockFile;
    lockFile = await WithInstalledGame(root, lockFile, environment, options.CancellationToken);
    // The content packages of local paths have their entry for the environment
    // (protocol/lip-package.7.scd, "Content packages").
    if (_archiveProvider is ArchiveProvider provider) {
      provider.ContentEnvironment = environment;
    }

    // The content that no package owns is adopted at the start of every workspace operation, but
    // not by a dry run (protocol/lip-workspace.7.scd, "Adoption").
    if (!options.DryRun && !_preparing) {
      lockFile = await Adopt(root, lockFile, environment, options.CancellationToken);
    }

    Resolver resolver = CreateResolver(GameOf(lockFile));
    foreach (LockedPackage package in lockFile.Packages) {
      if (package.Commit is string commit
          && Ref.TryParse(package.Ref, out Ref? source, out _)) {
        resolver.PinCommit(source, commit);
      }
    }

    bool roleVariants = RoleVariantsOn(environment);
    Workspace? workspace = null;
    workspace = new Workspace(root, lockFile, environment, resolver, new GraphSolver(
        new InstalledPackageResolver(
            resolver, c => AsInstalled(workspace!, c),
            (source, range) => InstalledContent(workspace!, source, range), uninstall)) {
      LegacyRoleVariants = roleVariants,
      Local = uninstall ? LocalSatisfaction.Uninstall
          : recorded is not null && recorded.Side == environment.Side.ToSpecString()
              && recorded.Platform == environment.Platform ? LocalSatisfaction.Installed
          : LocalSatisfaction.None,
    }) {
      RoleVariants = roleVariants,
      Origins = roleVariants ? ReadOrigins(lockFile, environment) : null,
      RecordedGame = stored.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id)),
      RecordedGameBuild = stored.Game,
    };
    resolver.SatisfiedLocally =
        (source, range) => MaySatisfyLocally(workspace, source, range);
    // The installed packages are the candidates of the tags that still point to their commits,
    // which the resolver then need not read again.
    if (!uninstall && workspace.Solver.Local == LocalSatisfaction.Installed) {
      foreach (LockedPackage package in lockFile.Packages) {
        try {
          resolver.KnowInstalled(PinnedCandidate(workspace, package));
        }
        catch (LipException ex) when (ex.Code == ErrorCodes.PkgInvalidState) {
          // Reported when the operation uses the package.
        }
      }
    }

    return workspace;
  }

  /// The lock with the game that the host reports (gameProvider): the game of the state file
  /// when the host reports one of its game versions, otherwise the game that it reports, added
  /// when the state file has no game; or none when the host reports none. Without a game
  /// provider, the lock as it is.
  private async Task<LockFile> WithInstalledGame(
      string root, LockFile lockFile, LipEnvironment environment,
      CancellationToken cancellationToken = default) {
    if (_gameProvider is null) {
      return lockFile;
    }

    int index = lockFile.Packages.FindIndex(p => VirtualGame.Is(p.Id));
    GameVersion? reportedGame =
        await _gameProvider.InstalledAsync(root, cancellationToken);
    if (reportedGame is null) {
      if (index < 0) {
        return lockFile;
      }

      RunTrace.Write("workspace", "The host reports no game, so the workspace has none");
      return lockFile with {
        Packages = [.. lockFile.Packages.Where((_, i) => i != index)],
        Game = null,
      };
    }

    if (VirtualGame.VersionOf(reportedGame) is not { } installed) {
      RunTrace.Write("workspace", $"The host reports the game {reportedGame.Build}, which is no"
          + " build; the state file says which game is installed");
      return lockFile;
    }

    LockedPackage? recorded = index >= 0 ? lockFile.Packages[index] : null;
    if (recorded is not null && IsGameVersionOf(lockFile, recorded, installed)) {
      return lockFile;
    }

    RunTrace.Write("workspace", $"The host reports the game {reportedGame.Build}");
    string hint = recorded is not null && Ref.TryParse(recorded.Ref, out Ref? source, out _)
        ? VirtualGame.BuildHint(source)
        : reportedGame.BuildHint;
    List<LockedPackage> packages = [.. lockFile.Packages];
    LockedPackage reported = VirtualGame.Locked(installed, hint, environment);
    if (index >= 0) {
      packages[index] = reported;
    } else {
      packages.Insert(0, reported);
    }

    return lockFile with {
      Packages = packages,
      Game = new LockedGame {
        Build = VirtualGame.IsBuild(reportedGame.Build)
            ? reportedGame.Build
            : VirtualGame.BuildOf(installed),
        BuildHint = VirtualGame.GameBuildHint(hint, environment.Side),
      },
    };
  }

  /// The game of a state file (LipClient.GameAsync): the build that it records with its
  /// build hint, or, without a build, that of the version of its package of the game; null
  /// when it has no game.
  internal static GameVersion? GameOf(LockFile lockFile) {
    if (lockFile.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id)) is not { } game) {
      return null;
    }

    if (lockFile.Game is { } record && VirtualGame.Describe(record.Build, record.BuildHint)
        is { } described) {
      return described;
    }

    string hint = Ref.TryParse(game.Ref, out Ref? source, out _)
        ? VirtualGame.GameBuildHint(VirtualGame.BuildHint(source),
            McmodSideExtensions.TryParse(lockFile.Side, out McmodSide side) ? side : McmodSide.Server)
        : "";
    return SemVersion.TryParse(game.Version, SemVersionStyles.Strict, out SemVersion? version)
        ? VirtualGame.Describe(VirtualGame.BuildOf(version), hint)
        : null;
  }

  /// The game of a workspace as the candidate of a source of it when it fits the source and the
  /// range (protocol/lip-package.7.scd, "The game"): its build satisfies the range, and the build
  /// hint that the source asks for on the side of the workspace is that of the game.
  private static IEnumerable<Candidate> InstalledGame(
      Workspace workspace, Ref source, IVersionConstraint? range) {
    if (workspace.Lock.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id)) is not { } game
        || !SemVersion.TryParse(game.Version, SemVersionStyles.Strict, out _)
        || PlannedGameVersion(workspace.Lock, game) is not { } version
        || !Ref.TryParse(game.Ref, out Ref? recorded, out _)
        || VirtualGame.GameBuildHint(VirtualGame.BuildHint(source), workspace.Environment.Side)
            != VirtualGame.GameBuildHint(VirtualGame.BuildHint(recorded), workspace.Environment.Side)) {
      return [];
    }

    // A version that the source names is a range that the game versions of that version alone
    // satisfy (protocol/lip-workspace.7.scd, "The game").
    SemVersion? named = source.GitRef is { Kind: GitRefKind.Version } gitRef
        && SemVersion.TryParse(gitRef.Name, SemVersionStyles.Strict, out SemVersion? v)
        ? v
        : null;
    return VirtualGame.Satisfies(range, version)
        && (named is null || VirtualGame.Satisfies(new ExactVersionConstraint(named), version))
        ? [Resolver.GameCandidate(version, source, workspace.Environment)]
        : [];
  }

  /// A resolver whose notes about how it reads a package (such as a tooth.json whose version
  /// differs from its tag) go to the run trace, not to the user.
  private Resolver CreateResolver(GameVersion? currentGame = null) => new(
      _archiveProvider,
      _archiveReader,
      message => RunTrace.Write("resolve", message),
      _downloadServerBuilds,
      _memo ?? _resolverCache,
      _sourceProvider,
      currentGame) { PrefetchProvided = _profile.Concurrent };

  /// The installed package with the identity, version and commit of a candidate, with the
  /// source of the candidate; otherwise the candidate. Such a package is not replaced
  /// (protocol/lip-workspace.7.scd, "Operations"), so it is planned with the package file the state
  /// file records, whatever the package file of the candidate says.
  private Candidate AsInstalled(Workspace workspace, Candidate candidate) =>
      // The game has no files to pin, and its candidates keep the game version they are.
      !VirtualGame.Is(candidate.Source)
      && workspace.Index.Find(candidate.Package.Identity) is { } installed
      && IsSamePackage(workspace.Lock, installed, candidate)
          ? PinnedCandidate(workspace, installed) with { Source = candidate.Source }
          : candidate;

  /// Adopts unowned content of the workspace via IAssetHandler.ScanUnownedAsync
  /// (protocol/lip-workspace.7.scd, "Adoption"; protocol/lip-sdk.3.scd, "Host interfaces"): stores each
  /// returned item's archive in .lip/local and records it in the state file.
  private async Task<LockFile> Adopt(
      string root, LockFile lockFile, LipEnvironment environment,
      CancellationToken cancellationToken = default) {
    if (_assetHandler is null) {
      return lockFile;
    }

    List<PackageAssetState> installedStates = [
      .. lockFile.Packages
          .Where(p => !VirtualGame.Is(p.Id))
          .Select(p => ToPackageAssetState(p, environment)),
    ];
    IReadOnlyList<AdoptedContent> scanned = await _assetHandler.ScanUnownedAsync(
        new UnownedScanRequest(
            root, environment.Side.ToSpecString(), environment.Platform, installedStates),
        cancellationToken);
    if (scanned.Count == 0) {
      return lockFile;
    }

    HashSet<string> identities = [
      .. lockFile.Packages.Select(p => Fold(p.Identity)),
    ];
    List<LockedPackage> packages = [.. lockFile.Packages];
    int added = 0;
    foreach (AdoptedContent item in scanned) {
      cancellationToken.ThrowIfCancellationRequested();
      if (!identities.Add(Fold(item.Id))) {
        continue;
      }

      Ref source;
      PackageDocument document;
      try {
        document = PackageDocument.ParsePackageFile(item.Manifest);
        source = await _localContent.StoreAdoptedAsync(root, item, cancellationToken);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
          or PackageFormatException or ArgumentException) {
        RunTrace.Write("workspace", $"Not adopting {item.Id}: {ex.Message}");
        continue;
      }

      LockedPackage locked = new() {
        Manifest = document.Json,
        Variant = "",
        Explicit = true,
        Ref = source.ToString(),
        Files = [.. item.Files],
        AssetData = CloneAssetData(item.AssetData),
      };
      await _ui.PrintInfo($"Adopting {InternalPackages.Display(locked.Identity)}"
          + $" {locked.Version}, which no package installed, as an installed package.");
      packages.Add(locked);
      added++;
    }

    return added == 0 ? lockFile : lockFile with { Packages = packages };
  }

  private static PackageAssetState ToPackageAssetState(
      LockedPackage package, LipEnvironment environment) {
    IReadOnlyList<string> assetTypes = [];
    try {
      PackageEntry? entry = RecordedManifests.Parse(package.Manifest)
          .SelectEntry(package.Variant, environment);
      if (entry is not null) {
        assetTypes = [.. entry.Assets.Select(a => a.Type.ToToml()).Distinct(StringComparer.Ordinal)];
      }
    }
    catch (PackageFormatException) {
    }

    return new PackageAssetState(package.Identity, package.Files, assetTypes, CloneAssetData(package.AssetData));
  }

  private static Dictionary<string, JsonElement>? CloneAssetData(
      IReadOnlyDictionary<string, JsonElement>? assetData) =>
      assetData is { Count: > 0 }
          ? assetData.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal)
          : null;

  /// The candidates of a source of a content package in an operation (protocol/lip-workspace.7.scd,
  /// "Content packages"): the installed package of its identity, when its version satisfies the
  /// range; none otherwise. Null for any other source.
  private IEnumerable<Candidate>? InstalledContent(
      Workspace workspace, Ref source, IVersionConstraint? range) {
    // The game that the host reports is a candidate of the game (protocol/lip-package.7.scd,
    // "Dependency kinds"), first; on the side client, the only one.
    if (VirtualGame.Is(source)) {
      return InstalledGame(workspace, source, range);
    }

    if (!InternalPackages.IsContent(source)) {
      return null;
    }

    List<Candidate> candidates = [];
    foreach (LockedPackage package in workspace.Lock.Packages.Where(p =>
        SameIdentity(p.Identity, Package.GetIdentity(source.Target, source.Variant)))) {
      try {
        Candidate installed = PinnedCandidate(workspace, package);
        if (range?.IsSatisfiedBy(installed.Package.Version) ?? true) {
          candidates.Add(installed with { Source = source });
        }
      }
      catch (LipException ex) when (ex.Code == ErrorCodes.PkgInvalidState) {
        RunTrace.Write("resolve", $"Cannot use the installed {package.Identity}: {ex.Message}");
      }
    }

    return candidates;
  }

  /// A resolver whose candidates are mapped, for the graph solver; the candidates of a content
  /// package are those that installed gives. An uninstall has no other game than the installed
  /// one.
  private sealed class InstalledPackageResolver(
      IResolver resolver,
      Func<Candidate, Candidate> map,
      Func<Ref, IVersionConstraint?, IEnumerable<Candidate>?> installed,
      bool uninstall)
      : ICausalResolver, ISpeculativeResolver, IRoleVariantResolver {
    // A dependency on a role variant of a package read from a tooth.json is the wrapped
    // resolver's, when it reads role variants (RoleVariants); no content package and no game is
    // one.
    public async IAsyncEnumerable<Candidate> ResolveToothJsonDependency(
        Ref source,
        IVersionConstraint? range,
        LipEnvironment environment,
        Action<ResolveDiagnostic> onDiagnostic) {
      if (resolver is IRoleVariantResolver roles && installed(source, range) is null) {
        await foreach (Candidate candidate in roles.ResolveToothJsonDependency(
            source, range, environment, onDiagnostic)) {
          yield return map(candidate);
        }

        yield break;
      }

      await foreach (Candidate candidate in ResolveLazyWithCauses(
          source, range, environment, onDiagnostic)) {
        yield return candidate;
      }
    }

    // Reading ahead is the wrapped resolver's, when it reads ahead.
    public IDisposable BeginSpeculation() =>
        resolver is ISpeculativeResolver speculative ? speculative.BeginSpeculation() : NoScope.Instance;

    public void Prefetch(Ref source, IVersionConstraint? range, LipEnvironment environment) {
      if (!VirtualGame.Is(source) && !InternalPackages.IsContent(source)) {
        (resolver as ISpeculativeResolver)?.Prefetch(source, range, environment);
      }
    }

    /// Whether the candidates that installed gives for a source are followed by those of the
    /// resolver: for the game on the side server, whose other versions the builds list names.
    private bool AlsoResolved(Ref source, LipEnvironment environment) =>
        !uninstall && VirtualGame.Is(source) && environment.Side == McmodSide.Server;

    private sealed class NoScope : IDisposable {
      public static readonly NoScope Instance = new();

      public void Dispose() {
      }
    }

    public async IAsyncEnumerable<Candidate> ResolveLazy(
        Ref source,
        IVersionConstraint? range,
        LipEnvironment environment,
        Action<string>? onDiagnostic = null) {
      List<Candidate> given = [.. installed(source, range) ?? []];
      foreach (Candidate candidate in given) {
        yield return map(candidate);
      }

      if ((given.Count > 0 || (uninstall && VirtualGame.Is(source)))
          && !AlsoResolved(source, environment)) {
        yield break;
      }

      await foreach (Candidate candidate in resolver.ResolveLazy(
          source, range, environment, onDiagnostic)) {
        if (!given.Any(g => g.Package.Version == candidate.Package.Version)) {
          yield return map(candidate);
        }
      }
    }

    // The exceptions behind the diagnostics of the resolver it wraps, when it hands them over.
    public async IAsyncEnumerable<Candidate> ResolveLazyWithCauses(
        Ref source,
        IVersionConstraint? range,
        LipEnvironment environment,
        Action<ResolveDiagnostic> onDiagnostic) {
      List<Candidate> given = [.. installed(source, range) ?? []];
      foreach (Candidate candidate in given) {
        yield return map(candidate);
      }

      if ((given.Count > 0 || (uninstall && VirtualGame.Is(source)))
          && !AlsoResolved(source, environment)) {
        yield break;
      }

      IAsyncEnumerable<Candidate> candidates = resolver is ICausalResolver withCauses
          ? withCauses.ResolveLazyWithCauses(source, range, environment, onDiagnostic)
          : resolver.ResolveLazy(
              source, range, environment, d => onDiagnostic(new ResolveDiagnostic(d, null)));
      await foreach (Candidate candidate in candidates) {
        if (!given.Any(g => g.Package.Version == candidate.Package.Version)) {
          yield return map(candidate);
        }
      }
    }
  }

  /// The state file protocol/lip-compatibility.7.scd, "tooth_lock.json" derives from the
  /// tooth_lock.json of a workspace without a state file, for its environment; null when it has
  /// none that Section 3 reads. With resolveCommits, the commit of each package is that of the tag
  /// "v&lt;version&gt;" of its remote repository, and it fails when that cannot be obtained.
  private async Task<LockFile?> ReadToothLock(
      string root, LipEnvironment environment, bool resolveCommits) {
    if (ToothLockMigration.Read(_fs, root) is not { } members) {
      return null;
    }

    if (resolveCommits) {
      await _ui.PrintInfo(
          $"Migrating {ToothLockMigration.FileName} of lip v0.x to the state file.");
    }

    return await ToothLockMigration.Derive(
        members, _fs, root, environment, resolveCommits ? TagCommit : null);
  }

  /// The commit the tag "v&lt;version&gt;" of a remote repository points to, or null when it
  /// cannot be obtained.
  private async Task<string?> TagCommit(string repo, SemVersion version) {
    if (!GitRef.TryParse(version.ToString(), out GitRef? gitRef, out _)) {
      return null;
    }

    try {
      return await _archiveProvider.ResolveGitRef(repo, gitRef);
    }
    catch (ArchiveUnavailableException) {
      return null;
    }
  }

  /// Takes the workspace lock, then finishes or undoes what an interrupted operation left in the
  /// journal. A dry run writes nothing, so it takes no lock and only reports the journal.
  private async Task<WorkspaceMutex?> BeginOperation(McmodOperationOptions options) {
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    if (_preparing) {
      return null;
    }

    if (options.DryRun) {
      // A dry run changes no file but the entries of the cache (protocol/lip.1.scd, "Dry run").
      await RecoverInterrupted(root, options);
      return null;
    }

    _lockStore.CreateLipDirectory(root);
    WorkspaceMutex mutex = await TakeLock(root, options);
    RunTrace.Write("workspace", $"Took the workspace lock {_lockStore.GetMutexPath(root)}");
    try {
      await RecoverInterrupted(root, options);
    }
    catch {
      mutex.Dispose();
      throw;
    }

    return mutex;
  }

  /// The journal of the operation applying changes to a workspace.
  private string JournalPath(string root) => _lockStore.GetJournalPath(root);

  private async Task RecoverInterrupted(string root, McmodOperationOptions options) {
    string journal = JournalPath(root);
    if (!_fs.File.Exists(journal)) {
      return;
    }

    if (options.DryRun) {
      await _ui.PrintWarning(
          "An interrupted lip operation left changes in this workspace, which the next install,"
          + " uninstall or update finishes or undoes. The dry run plans with the workspace as it"
          + " is now.");
      return;
    }

    RunTrace.Write("workspace", $"Recovering the interrupted operation recorded in {journal}");
    WorkspaceTransaction.RecoveryResult result = WorkspaceTransaction.Recover(
        _fs,
        journal,
        commitLock: () => _lockStore.CommitStaged(root),
        discardLock: () => _lockStore.DiscardStaged(root))!;
    RunTrace.Write("workspace", $"Recovery: started {result.Started ?? "(unknown)"},"
        + $" {(result.Committed ? "committed" : "not committed")}, {result.Changes} changes,"
        + $" {result.Errors.Count} errors");
    foreach (Exception error in result.Errors) {
      RunTrace.Write("workspace", $"Recovery error: {error}");
    }

    string started = result.Started is null ? "" : $" (it started at {result.Started})";
    string errors = string.Concat(result.Errors.Select(e => $"\n  - {e.Message}"));
    if (result.Committed) {
      await _ui.PrintInfo(
          $"Finished an interrupted lip operation that had completed{started}: deleted the"
          + " backups it left.");
      if (result.Errors.Count > 0) {
        await _ui.PrintWarning($"Some of them could not be deleted:{errors}");
      }

      return;
    }

    if (result.Errors.Count > 0) {
      throw new LipException(
          ErrorCodes.PkgInterrupted,
          $"A lip operation on this workspace was interrupted{started}, and lip cannot undo all"
          + $" of its changes yet:{errors}\nFix the problem (e.g. stop the server and other"
          + " programs using these files), then run lip again; it retries the rest. Do not delete"
          + $" '{journal}': it records what is left to undo.",
          // The exceptions behind the list, so that the report and the hints (e.g. for a file
          // in use) see them.
          result.Errors.Count == 1
              ? result.Errors[0]
              : new AggregateException("The changes that could not be undone.", result.Errors));
    }

    await _ui.PrintWarning(
        $"A lip operation on this workspace was interrupted{started}; undid its"
        + $" {result.Changes} changes. The workspace and its state file are as they were"
        + " before it.");
  }

  /// The platform of every environment, whatever system lip runs on (protocol/lip.1.scd,
  /// "Environment").
  public const string Platform = "win-x64";

  /// The environment of the workspace (protocol/lip.1.scd, "Environment"): that of the engine
  /// (HostProfile), for lip the side server and the platform win-x64. Fails when the state file
  /// records another side, or, on the side server, another platform; a state file of linux-x64
  /// is already read as one of win-x64 (LinuxWorkspace). On the side client, the platform is the
  /// one that the state file records, or without one that of the engine
  /// (protocol/lip-workspace.7.scd, "Workspaces of the client").
  private LipEnvironment DetermineEnvironment(LockFile? lockFile) {
    string wanted = _side.ToSpecString();
    if (lockFile?.Side is { } side && side != wanted) {
      throw new LipException(
          ErrorCodes.PkgInvalidState,
          $"The state file {WorkspaceFile} records the side \"{side}\" in its"
          + (_side == McmodSide.Server
              ? $" \"side\" field, but lip manages server workspaces only (\"{wanted}\")."
                + " Client workspaces are managed by launchers such as LeviLauncher."
              : $" \"side\" field, but this workspace is managed as one of the side"
                + $" \"{wanted}\"."));
    }

    if (_side == McmodSide.Client) {
      return new LipEnvironment(McmodSide.Client, lockFile?.Platform ?? _profile.Platform);
    }

    if (lockFile?.Platform is { } platform && platform != _profile.Platform) {
      throw new LipException(
          ErrorCodes.PkgInvalidState,
          $"The state file {WorkspaceFile} records the platform \"{platform}\", but lip installs"
          + $" packages for the platform \"{_profile.Platform}\" only"
          + (_profile.Platform == Platform ? ", on every system" : "")
          + ". Install the packages again in a new workspace.");
    }

    return new LipEnvironment(_side, _profile.Platform);
  }

  /// Whether the role variants of the workspaces of the client apply (protocol/lip-workspace.7.scd,
  /// "Role variants"): with HostProfile.LegacyRoleVariants, in a workspace of the client.
  private bool RoleVariantsOn(LipEnvironment environment) =>
      _profile.LegacyRoleVariants && environment.Side == McmodSide.Client;

  /// Parses package arguments; local paths are relative to the workspace root, which is the
  /// current directory of lip.
  private List<(string, PackageRequest)> ParseRequests(IReadOnlyList<string> packages) {
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    return [.. packages.Select(p => (p, PackageArguments.Parse(p, root, _fs)))];
  }

  /// The first candidate of every request: the package the request names. Fails when a request
  /// has no candidate, or, unless allowSameIdentity, when two requests name the same package
  /// (protocol/lip-install.1.scd).
  private async Task<List<Candidate>> RequestedCandidates(
      Workspace workspace,
      List<(string Argument, PackageRequest Request)> requests,
      bool allowSameIdentity = false) {
    List<Candidate> candidates = [];
    using IDisposable? ahead = ReadAhead(workspace, requests.Select(r => r.Request));
    foreach ((string argument, PackageRequest request) in requests) {
      Candidate candidate = await FirstCandidate(workspace, argument, request);
      await CheckClientBuild(workspace, argument, candidate);
      string identity = candidate.Package.Identity;
      // A workspace holds one package of the server, whatever its variant
      // (protocol/lip-workspace.7.scd, "Valid states", rule 3); said here, before the solver tries
      // every version of both.
      if (VirtualGame.Is(candidate.Source)) {
        int otherServer = candidates.FindIndex(c => VirtualGame.Is(c.Source)
            && !SameIdentity(c.Package.Identity, identity));
        if (otherServer >= 0) {
          throw new LipException(
              ErrorCodes.PkgAlreadyInstalled,
              $"The arguments '{requests[otherServer].Argument}' and '{argument}' name two"
              + $" variants of the server {VirtualGame.Id}, which a workspace holds"
              + " once. Install one of them only.");
        }

        if (workspace.Lock.Packages.FirstOrDefault(p => !SameIdentity(p.Identity, identity)
                && Ref.TryParse(p.Ref, out Ref? installed, out _)
                && VirtualGame.Is(installed))
            is LockedPackage server) {
          throw new LipException(
              ErrorCodes.PkgAlreadyInstalled,
              $"'{argument}' is the server {VirtualGame.Id}, and the workspace already"
              + $" holds its variant '{server.Identity}', which a workspace holds once. Uninstall"
              + $" '{server.Identity}' first, or the packages that need it.");
        }
      }

      int earlier = candidates.FindIndex(c => SameIdentity(c.Package.Identity, identity));
      if (!allowSameIdentity && earlier >= 0) {
        throw new LipException(
            ErrorCodes.PkgAlreadyInstalled,
            $"The arguments '{requests[earlier].Argument}' and '{argument}' both name the package"
            + $" '{identity}'. Request each package once.");
      }

      candidates.Add(candidate);
    }

    return candidates;
  }

  private async Task<Candidate> FirstCandidate(
      Workspace workspace, string argument, PackageRequest request) {
    OperationScope.Token.ThrowIfCancellationRequested();
    // A remote repository is named as every other message names its package.
    string named = request.Ref.Kind == RefKind.Spec ? PackageDisplay.Name(request.Ref) : argument;
    await _ui.PrintInfo($"Resolving {named}...");
    if (request.Local is { } local) {
      RunTrace.Write("resolve", $"'{argument}' is the installed {local.Package.Identity}"
          + $"@{local.Package.Version}");
      return local;
    }

    List<ResolveDiagnostic> diagnostics = [];
    await foreach (Candidate candidate in workspace.Resolver.ResolveLazyWithCauses(
        request.Ref, request.Range, workspace.Environment, diagnostics.Add)) {
      RunTrace.Write("resolve", $"'{argument}' is {candidate.Package.Identity}"
          + $"@{candidate.Package.Version} from {candidate.Archive.Key}");
      return candidate;
    }

    const int Shown = 10;
    string summary = $"No package found for '{argument}' that can be installed in this workspace"
        + $" ({workspace.Environment.Side.ToSpecString()}, {workspace.Environment.Platform}).";
    (RoleVariantFailure? missingRole, string roleNote) =
        await MissingRole(workspace, request, diagnostics);
    string message = summary
        + (diagnostics.Count == 0 ? "" : " Every place lip looked failed:" + string.Concat(
            diagnostics.Take(Shown).Select(d => $"\n  - {d.Message}")))
        + (diagnostics.Count > Shown ? $"\n  ... and {diagnostics.Count - Shown} more" : "")
        + roleNote;
    if (missingRole is RoleVariantFailure failure) {
      string roleCode = failure switch {
        RoleVariantFailure.ClientVariantNotInPackageFile => ErrorCodes.PkgClientVariantInToml,
        RoleVariantFailure.ClientVariantNotInToothJson => ErrorCodes.PkgClientVariantInTooth,
        RoleVariantFailure.ClientBuildInRoleVariant => ErrorCodes.PkgClientBuildInRole,
        _ => ErrorCodes.PkgUnresolved,
      };
      throw new RoleVariantException(roleCode, failure, message);
    }
    // The exceptions behind the diagnostics are kept as causes, so that the failure report
    // shows them and their hints (e.g. for network failures) apply. The summary as their
    // message is part of the message above, so it is not shown twice.
    List<Exception> causes = [.. diagnostics.Select(d => d.Cause).OfType<Exception>()];
    if (causes.Count == 0) {
      // When the package was found, the reasons above say what is wrong; spelling advice fits
      // only when nothing (or a repository without versions, maybe the wrong one) was found.
      bool notFound = diagnostics.All(
          d => d.Message.Contains("has no version tags", StringComparison.Ordinal));
      throw new LipException(ErrorCodes.PkgUnresolved, notFound
          ? message + "\nCheck the spelling of the package and the version you asked for."
          : message);
    }

    throw new LipException(ErrorCodes.PkgUnresolved, message, new AggregateException(summary, causes));
  }

  /// Solves the requests with the installed packages pinned, except the unpinned identities;
  /// pinnedAs gives, by folded identity, the candidate an installed package is pinned as. When
  /// that fails, solves them again with only the explicitly installed packages pinned, trying
  /// the installed versions of the dependency packages first. With preferDependencyPackages,
  /// the dependency packages are only tried first from the start, so that they give way to the
  /// requested packages' earlier candidates. The installed packages of the identities of keep
  /// stay pinned throughout, like the explicitly installed ones.
  private async Task<SetPlan> MakePlan(
      Workspace workspace,
      IReadOnlyList<PackageRequest> requests,
      IReadOnlyCollection<string> unpinned,
      IReadOnlyCollection<string> explicitIdentities,
      IReadOnlyDictionary<string, Candidate>? pinnedAs = null,
      bool preferDependencyPackages = false,
      IReadOnlyCollection<string>? keep = null) {
    HashSet<string> unpinnedSet = [.. unpinned.Select(Fold)];
    HashSet<string> explicitSet = [.. explicitIdentities.Select(Fold)];
    HashSet<string> keepSet = [.. (keep ?? []).Select(Fold)];

    List<Candidate> pinnedAll = [
      .. workspace.Lock.Packages
          .Where(p => !unpinnedSet.Contains(Fold(p.Identity)))
          .Select(p => pinnedAs?.GetValueOrDefault(Fold(p.Identity))
              ?? PinnedCandidate(workspace, p)),
    ];
    List<Candidate> pinnedExplicit = [];
    List<Candidate> preferred = [];
    foreach (Candidate candidate in pinnedAll) {
      string identity = Fold(candidate.Package.Identity);
      (explicitSet.Contains(identity) || keepSet.Contains(identity) ? pinnedExplicit : preferred)
          .Add(candidate);
    }

    SolvedGraph graph;
    try {
      graph = preferDependencyPackages
          ? await workspace.Solver.SolveGraph(
              requests, pinnedExplicit, workspace.Environment, preferred)
          : await workspace.Solver.SolveGraph(requests, pinnedAll, workspace.Environment);
    }
    catch (DependencyResolutionException withInstalled) {
      if (preferDependencyPackages || preferred.Count == 0) {
        throw;
      }

      // In full, with its causes, since only the retry's failure is thrown if the retry fails.
      RunTrace.Write("resolve", "With every installed package kept: " + withInstalled);
      string reason = (withInstalled.Reasons.FirstOrDefault()?.Split('\n')[0]
          ?? withInstalled.Message).TrimEnd('.', ':');
      await _ui.PrintInfo(
          $"The installed dependency packages do not fit the request ({reason}); choosing their"
          + " versions again.");
      graph = await workspace.Solver.SolveGraph(
          requests, pinnedExplicit, workspace.Environment, preferred);
    }

    // Keep what the requests and the explicitly installed packages need.
    HashSet<int> needed = [];
    Stack<int> pending = new(graph.RequestSatisfiers.Where(i => i >= 0));
    // The game stays, whether a package needs it or not: no operation removes it
    // (protocol/lip-package.7.scd, "The game").
    for (int i = 0; i < graph.Order.Count; i++) {
      if (explicitSet.Contains(Fold(graph.Order[i].Package.Identity))
          || VirtualGame.Is(graph.Order[i].Package.Id)) {
        pending.Push(i);
      }
    }

    while (pending.TryPop(out int index)) {
      if (needed.Add(index)) {
        foreach (int dependency in graph.Dependencies[index]) {
          pending.Push(dependency);
        }
      }
    }

    HashSet<string> finalExplicit = [
      .. explicitSet,
      .. graph.RequestSatisfiers.Where(i => i >= 0)
          .Select(i => Fold(graph.Order[i].Package.Identity)),
    ];
    Dictionary<string, string> notes = new(StringComparer.Ordinal);
    for (int i = 0; i < graph.Order.Count; i++) {
      if (needed.Contains(i) && graph.Notes?[i] is string note) {
        notes[Fold(graph.Order[i].Package.Identity)] = note;
      }
    }

    // Strict transitive dependencies for each member in needed: P may override files of O when
    // P reaches O in the dependency graph and O does not reach P (protocol/lip-workspace.7.scd).
    // Only the members that may be installed need them: all of them when a kept package may be
    // installed again for an override.
    bool overrides = workspace.Lock.Packages.Any(p => p.Overrides is { Count: > 0 });
    List<int> installing = [
      .. needed.Where(i => overrides
          || workspace.Index.Find(graph.Order[i].Package.Identity) is not { } installed
          || !IsSamePackage(workspace.Lock, installed, graph.Order[i])),
    ];
    Dictionary<int, HashSet<int>> reachable = [];
    Stack<int> unvisited = new(installing);
    while (unvisited.TryPop(out int start)) {
      if (reachable.ContainsKey(start)) {
        continue;
      }

      HashSet<int> visited = [];
      Stack<int> stack = new(graph.Dependencies[start]);
      while (stack.TryPop(out int dep)) {
        if (needed.Contains(dep) && visited.Add(dep)) {
          foreach (int next in graph.Dependencies[dep]) {
            stack.Push(next);
          }
        }
      }
      reachable[start] = visited;
      foreach (int dep in visited) {
        if (!reachable.ContainsKey(dep)) {
          unvisited.Push(dep);
        }
      }
    }

    Dictionary<string, HashSet<string>> overridableOwners = new(StringComparer.Ordinal);
    foreach (int i in installing) {
      HashSet<string> strict = new(StringComparer.Ordinal);
      foreach (int j in reachable[i]) {
        if (j != i && !reachable[j].Contains(i)) {
          strict.Add(Fold(graph.Order[j].Package.Identity));
        }
      }
      overridableOwners[Fold(graph.Order[i].Package.Identity)] = strict;
    }

    return new SetPlan(
        [.. graph.Order.Where((_, i) => needed.Contains(i))],
        finalExplicit,
        notes,
        overridableOwners);
  }

  #endregion

  #region Applying

  /// What an operation changes, in order, and how the state file entries left at the end are
  /// ordered and marked.
  private sealed record ChangeSet(
      List<Change> Changes, Func<List<LockedPackage>, Task<List<LockedPackage>>> Finish);

  private abstract record Change;

  private sealed record UninstallChange(LockedPackage Package) : Change;

  /// Note: why the package is not the newest version, or null.
  private sealed record InstallChange(
      Candidate Candidate,
      bool Explicit,
      string? Note = null,
      IReadOnlySet<string>? OverridableOwners = null) : Change;

  /// The changes from the installed packages to the planned package set: uninstalling what
  /// leaves or changes (in reverse installation order), then installing what enters (in
  /// installation order).
  private async Task<ChangeSet> Changes(Workspace workspace, McmodOperationOptions options, SetPlan plan) {
    Dictionary<string, Candidate> members = plan.Members.ToDictionary(
        c => Fold(c.Package.Identity), StringComparer.Ordinal);

    // The identities of the packages that stay exactly as installed.
    HashSet<string> kept = [
      .. workspace.Lock.Packages
          .Where(p => members.TryGetValue(Fold(p.Identity), out Candidate? member)
              && IsSamePackage(workspace.Lock, p, member))
          .Select(p => Fold(p.Identity)),
    ];

    // When a replaced package O is overridden by a kept package P, reinstall P so it cleanly
    // re-overrides O's new files. When O is only uninstalled, P stays and drops that override,
    // or takes over the override that O had of the same file, which counts as P's own
    // (protocol/lip-workspace.7.scd, "Installing and uninstalling").
    GoneOwners gone = new(workspace, [
      .. workspace.Lock.Packages.Select(p => Fold(p.Identity)).Where(k => !members.ContainsKey(k)),
    ]);
    bool changed;
    do {
      changed = false;
      foreach (LockedPackage package in workspace.Lock.Packages) {
        string key = Fold(package.Identity);
        if (!kept.Contains(key) || package.Overrides is null or { Count: 0 }) {
          continue;
        }

        if (package.Overrides.Any(o => gone.Effective(o) is { } effective
            && Fold(effective.Owner) is var owner
            && !kept.Contains(owner) && members.ContainsKey(owner))) {
          kept.Remove(key);
          changed = true;
        }
      }
    }
    while (changed);

    List<Change> changes = [];
    foreach (LockedPackage package in Enumerable.Reverse(workspace.Lock.Packages)) {
      if (!kept.Contains(Fold(package.Identity))) {
        changes.Add(new UninstallChange(gone.Uninstalled(package)));
      }
    }

    foreach (Candidate candidate in plan.Members) {
      string key = Fold(candidate.Package.Identity);
      if (!kept.Contains(key)) {
        changes.Add(new InstallChange(
            candidate,
            plan.Explicit.Contains(key),
            plan.Notes.GetValueOrDefault(key),
            plan.OverridableOwners.GetValueOrDefault(key)));
      }
    }

    async Task<List<LockedPackage>> Finish(List<LockedPackage> remaining) {
      // The state file lists the members of the new set in installation order.
      List<LockedPackage> final = [];
      Dictionary<string, LockedPackage> left = new(StringComparer.Ordinal);
      foreach (LockedPackage package in remaining) {
        left.TryAdd(Fold(package.Identity), package);
      }

      foreach (LockedPackage package in plan.Members.Select(c => left[Fold(c.Package.Identity)])) {
        string key = Fold(package.Identity);
        bool isExplicit = plan.Explicit.Contains(key);
        if (isExplicit != package.Explicit && kept.Contains(key)) {
          await _ui.PrintInfo((options.DryRun ? "Dry run: would mark" : "Marking")
              + $" {PackageDisplay.Name(package)} {package.Version} as "
              + (isExplicit ? "explicitly installed." : "not explicitly installed."));
        }

        LockedPackage entry = package with { Explicit = isExplicit };
        if (kept.Contains(key)) {
          entry = gone.Kept(entry);
        }

        // A kept package requested by another source, e.g. "<repo>@<version>" for a package
        // installed from "<repo>", records the source it is requested by now; but a content
        // package keeps the file below .lip/local that holds its archive (protocol/
        // lip-workspace.md, "Content packages").
        if (!plan.AsRecorded && isExplicit && kept.Contains(key)
            && !InternalPackages.IsContent(package.Id)
            && members.TryGetValue(key, out Candidate? member)
            && member.Source.ToString() != package.Ref) {
          entry = entry with { Ref = member.Source.ToString() };
        }

        final.Add(entry);
      }

      return final;
    }

    return new ChangeSet(changes, Finish);
  }

  /// The changes of an operation without dependencies (McmodOperationOptions.NoDependencies):
  /// uninstalling the targets, in reverse installation order, then installing the requested
  /// packages, each replacing the installed package of its identity unless it is that package,
  /// all of them explicitly installed. No dependency is solved.
  private async Task<ChangeSet> WithoutDependencies(
      Workspace workspace,
      List<Candidate> requested,
      List<LockedPackage> targets,
      IReadOnlyCollection<string>? unmarked = null) {
    await _ui.PrintWarning(
        "Without dependencies, the packages that the workspace keeps may miss some of theirs.");
    List<Change> changes = [];
    HashSet<string> gone = [.. targets.Select(p => Fold(p.Identity))];
    HashSet<string> explicitNow = [.. requested.Select(c => Fold(c.Package.Identity))];
    GoneOwners goneOwners = new(workspace, [.. gone.Where(k => !explicitNow.Contains(k))]);
    foreach (LockedPackage package in Enumerable.Reverse(workspace.Lock.Packages)) {
      if (gone.Contains(Fold(package.Identity))) {
        changes.Add(new UninstallChange(goneOwners.Uninstalled(package)));
      }
    }

    foreach (Candidate candidate in requested) {
      LockedPackage? installed = workspace.Lock.Packages.FirstOrDefault(
          p => SameIdentity(p.Identity, candidate.Package.Identity));
      if (installed is not null && IsSamePackage(workspace.Lock, installed, candidate)) {
        continue;
      }

      if (installed is not null) {
        changes.Add(new UninstallChange(goneOwners.Uninstalled(installed)));
      }

      changes.Add(new InstallChange(candidate, true));
    }

    HashSet<string> explicitNoMore = [.. (unmarked ?? []).Select(Fold)];
    return new ChangeSet(changes, remaining => Task.FromResult<List<LockedPackage>>([
      .. remaining.Select(goneOwners.Kept)
          .Select(p => explicitNow.Contains(Fold(p.Identity)) ? p with { Explicit = true }
          : explicitNoMore.Contains(Fold(p.Identity)) ? p with { Explicit = false }
          : p),
    ]));
  }

  /// The lock as the state file would hold it if no package changed the source that is
  /// recorded for it, nor its place in the list: each package that recorded has too with the
  /// source that recorded has for it, in the order of recorded, then the others.
  private static LockFile AsRecorded(LockFile lockFile, LockFile recorded) {
    Dictionary<string, int> places = new(StringComparer.Ordinal);
    for (int i = 0; i < recorded.Packages.Count; i++) {
      places.TryAdd(Fold(recorded.Packages[i].Identity), i);
    }

    int Place(LockedPackage package) =>
        places.TryGetValue(Fold(package.Identity), out int place) ? place : int.MaxValue;

    return lockFile with {
      Packages = [
        .. lockFile.Packages.OrderBy(Place).Select(
            p => Place(p) is var place && place != int.MaxValue
                ? p with { Ref = recorded.Packages[place].Ref }
                : p),
      ],
    };
  }

  /// Plans every change against a view of the workspace as the earlier changes leave it, so
  /// that every check and every fetch happens before anything changes; then applies the plans
  /// in one transaction and writes the state file last. A failure while applying (or
  /// cancellation) undoes every change and leaves the state file as it was
  /// (protocol/lip-workspace.7.scd, "Atomicity"). In a dry run, reports the plans instead. Returns
  /// what it changed, or, in a dry run, would change.
  private async Task<OperationResult> Execute(
      Workspace workspace, McmodOperationOptions options, ChangeSet changeSet) {
    if (_preparing) {
      return await FetchPrepared(changeSet, options.CancellationToken);
    }

    WorkspacePaths paths = WorkspacePaths.For(workspace.Environment, _profile.ProtectedDirs);
    WorkspaceView view = new(_fs, paths);
    List<LockedPackage> remaining = [.. workspace.Lock.Packages];
    List<(string Message, PackagePlan Plan)> plans = [];
    HashSet<PackagePlan> installs = new(ReferenceEqualityComparer.Instance);
    Dictionary<PackagePlan, LockedPackage> uninstalledByPlan =
        new(ReferenceEqualityComparer.Instance);
    // The archives of the content packages installed, to keep below .lip/local.
    List<ArchiveHandle> contentArchives = [];
    // The game, which the host installs outside the transaction (protocol/lip-workspace.7.scd,
    // "The game"): the version to install, and the game it replaces. No operation removes it.
    Candidate? gameInstall = null;
    LockedPackage? gameReplaced = null;
    // Assets are obtained ahead only while the changes are planned.
    using CancellationTokenSource prefetching =
        CancellationTokenSource.CreateLinkedTokenSource(options.CancellationToken);
    // A plan obtains no asset and checks no file (protocol/lip-sdk.3.scd, "Planning").
    bool planOnly = options.DryRun && PlanOnly;
    FileOwners? plannedOwners = null;
    Task prefetched = Task.CompletedTask;
    if (!planOnly) {
      if (changeSet.Changes.Count > 0) {
        plannedOwners = _installer.Owners(
            workspace.Root, workspace.Lock.Packages, workspace.Environment);
      }

      prefetched = PrefetchAssets(changeSet, options.DryRun, prefetching.Token);
    }

    HashSet<string> uninstalled = [];
    void Forget() {
      if (uninstalled.Count > 0) {
        remaining.RemoveAll(p => uninstalled.Contains(Fold(p.Identity)));
        uninstalled.Clear();
      }
    }

    try {
      foreach (Change change in changeSet.Changes) {
        options.CancellationToken.ThrowIfCancellationRequested();
        RunTrace.Write("workspace", "Planning " + change switch {
          UninstallChange(LockedPackage p) => $"to uninstall {p.Identity}@{p.Version}",
          InstallChange(Candidate c, bool e, _, _) => $"to install {c.Package.Identity}"
              + $"@{c.Package.Version} from {c.Archive.Key}{(e ? " (explicit)" : "")}",
          _ => change.GetType().Name,
        });
        switch (change) {
          case UninstallChange(LockedPackage package) when VirtualGame.Is(package.Id):
            gameReplaced = package;
            break;
          case InstallChange(Candidate game, _, _, _) when VirtualGame.Is(game.Package.Id):
            gameInstall = game;
            break;
          case UninstallChange(LockedPackage package): {
              string what = $" {PackageDisplay.Name(package)} {package.Version}";
              PackagePlan plan = (planOnly
                  ? _installer.PreviewUninstall(package, workspace.Root, workspace.Environment, paths)
                  : await _installer.PlanUninstall(
                      package, Context(workspace, options, plannedOwners!), view))
                  with { Version = package.Version };
              if (options.DryRun) {
                await _ui.PrintInfo($"Dry run: would uninstall {PackageDisplay.Name(package)}"
                    + $" {package.Version} ({Files(package.Files.Count)})");
              }

              plans.Add(("Uninstalling" + what, plan));
              uninstalledByPlan[plan] = package;
              uninstalled.Add(Fold(package.Identity));
              plannedOwners?.Release(package.Identity);
              break;
            }
          case InstallChange(Candidate installed, bool isExplicit, _, var overridable) install: {
              Forget();
              // The state file records the origin of each package installed (protocol/state.json.5.scd,
              // "The origin of a package file").
              if (workspace.RoleVariants && !planOnly && installed.Origin is LazyOrigin origin) {
                await origin.Get();
              }

              Candidate candidate = ContentSource(workspace, installed, contentArchives);
              // A package is named as the plan of a dry run names it; where it comes from is
              // said only when the name does not say it: for a URL and a local path.
              string from = candidate.Source.Kind == RefKind.Spec
                  ? ""
                  : $" from {candidate.Archive.Key}";
              string what = $" {PackageDisplay.NameAndVersion(candidate)}{from}";
              PackagePlan plan = (planOnly
                  ? _installer.PreviewInstall(candidate, workspace.Root, paths)
                  : await _installer.PlanInstall(
                      candidate, Context(workspace, options, plannedOwners!, overridable), view,
                      options.CancellationToken))
                  with { Version = candidate.Package.Version.ToString() };
              if (planOnly) {
                await _ui.PrintInfo($"Dry run: would install{what}");
              } else if (options.DryRun) {
                // The files are listed in the run trace only (McmodInstaller.PlanInstall).
                await _ui.PrintInfo(
                    $"Dry run: would install{what} ({Files(plan.OwnedFiles.Count)})");
              }

              if (install.Note is string note) {
                // In a dry run, it belongs to the line above.
                await _ui.PrintInfo(options.DryRun ? $"  {note}" : note);
              }

              plans.Add(("Installing" + what, plan));
              installs.Add(plan);
              remaining.Add(Locked(workspace, candidate, isExplicit, plan.OwnedFiles, plan.AssetData));
              foreach (string file in plan.OwnedFiles) {
                plannedOwners?.Add(file, candidate.Package.Identity);
              }

              break;
            }
          default:
            throw new ArgumentException(
                $"Internal error: lip planned an unknown kind of change ({change}). This is a bug"
                + " in lip.", nameof(changeSet));
        }
      }
    }
    finally {
      await prefetching.CancelAsync();
      await prefetched;
    }

    Forget();
    // The game stays unless another one replaces it, in the place of the one it replaces.
    LockedGame? gameRecord = null;
    if (gameInstall is not null) {
      string hint = VirtualGame.GameBuildHint(
          VirtualGame.BuildHint(gameInstall.Source), workspace.Environment.Side);
      LockedPackage game = VirtualGame.Locked(
          gameInstall.Package.Version, hint, workspace.Environment);
      int index = gameReplaced is null ? -1 : remaining.IndexOf(gameReplaced);
      if (index >= 0) {
        remaining[index] = game;
      } else {
        remaining.Insert(0, game);
      }

      gameRecord = new LockedGame {
        Build = await GameBuildOf(workspace, gameInstall.Package.Version, hint),
        BuildHint = hint,
      };
      if (options.DryRun) {
        await _ui.PrintInfo($"Dry run: would install the game {VirtualGame.Id}"
            + $" {gameInstall.Package.Version}"
            + (gameReplaced is null ? "" : $", replacing {gameReplaced.Version}"));
      }
    }

    if (gameInstall is not null && !options.DryRun) {
      await ConfirmGame(
          workspace, gameInstall.Package.Version, gameRecord!, gameReplaced,
          options.CancellationToken);
    }

    // Which hook commands run (protocol/lip-workspace.7.scd, "Confirming hook commands"): the plans
    // of the packages whose hooks do not run lose their steps that run them.
    Dictionary<string, string> confirmedHooks =
        await ConfirmHooks(workspace, options, plans, installs);

    LockFile final = LockWith(workspace, await changeSet.Finish(remaining));
    final = gameRecord is null
        ? WithRecordedGame(workspace, final)
        : final with { Game = gameRecord };
    final = final with {
      Packages = [
        .. final.Packages.Select(p => confirmedHooks.TryGetValue(Fold(p.Identity), out string? hash)
            ? p with { HooksConfirmed = hash }
            : p).Select(p => WithReadOrigin(workspace, p)),
      ],
    };
    if (planOnly) {
      _planned.Value!.Value = Planned(
          workspace, changeSet.Changes, final, gameInstall, gameReplaced, gameRecord);
      return plans.Count > 0 || gameInstall is not null
          ? OperationResult.Changed
          : OperationResult.Unchanged;
    }

    // Without a change to a package, the state file is all that the operation writes.
    OperationResult result = plans.Count > 0 || gameInstall is not null
        ? OperationResult.Changed
        : await _lockStore.Differs(workspace.Root, final)
            // Whether the file would keep its value but for the sources and the order of the
            // packages. A state file that does not exist has no value to keep.
            ? new OperationResult(
                Changes: true, OnlyStateFile: true,
                OnlySources: !await _lockStore.Differs(
                    workspace.Root, AsRecorded(final, workspace.Lock)))
            : OperationResult.Unchanged;
    RunTrace.Write("workspace", $"{plans.Count} package changes"
        + (result.OnlySources ? "; the sources that the state file records change"
            : result.OnlyStateFile ? "; the state file changes" : ""));
    if (options.DryRun) {
      return result;
    }

    options.CancellationToken.ThrowIfCancellationRequested();
    // The game is installed before the transaction, which the packages that need it follow;
    // the state file then records it, with the packages as before, which stays so when the
    // operation fails (protocol/lip-workspace.7.scd, "The game").
    if (gameInstall is not null) {
      await InstallGame(workspace, gameInstall, gameRecord!, options.CancellationToken);
      LockedPackage game = remaining.First(p => VirtualGame.Is(p.Id));
      await _lockStore.Save(workspace.Root, workspace.Lock with {
        Packages = [game, .. workspace.Lock.Packages.Where(p => !VirtualGame.Is(p.Id))],
        Game = gameRecord,
      });
    }

    if (plans.Count == 0) {
      await _lockStore.Save(workspace.Root, final);

      foreach (Exception error in _localContent.Prune(workspace.Root, final)) {
        RunTrace.Write("workspace", $"Cleanup warning: {error}");
        await _ui.PrintWarning(error.Message);
      }

      return result;
    }

    // The archives of the content packages, which their sources name, are kept before anything
    // changes (protocol/lip-workspace.7.scd, "Content packages").
    foreach (ArchiveHandle archive in contentArchives) {
      try {
        if (archive.StoredContent is var (blob, hash)) {
          await _localContent.StoreAsync(workspace.Root, blob, hash, options.CancellationToken);
        } else {
          _localContent.Store(workspace.Root, archive.Content!);
        }
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        throw WorkspaceErrors.Wrap(ex, "Cannot keep the archive of a content package in"
            + $" '{_localContent.Directory(workspace.Root)}'.");
      }
    }

    using WorkspaceTransaction transaction = new(
        _fs, JournalPath(workspace.Root), plans.SelectMany(p => p.Plan.WrittenPaths), paths);
    try {
      // The files each package installed owns as its writes happened: hook commands may have
      // changed which files matching preserve were kept (protocol/lip-workspace.7.scd, "Installing and
      // uninstalling"). Each write is checked against the owners as they are then.
      FileOwners owners = _installer.Owners(
          workspace.Root, workspace.Lock.Packages, workspace.Environment);
      Dictionary<string, ApplyResult> applied = new(StringComparer.Ordinal);
      foreach ((string message, PackagePlan plan) in plans) {
        await _ui.PrintInfo(message);
        ApplyResult applyResult =
            await _installer.Apply(plan, transaction, owners, options.CancellationToken);
        if (installs.Contains(plan)) {
          applied[Fold(plan.Name)] = applyResult;
        } else {
          owners.Release(plan.Name);
        }
      }

      // Phase 2 of IAssetHandler: FinalizeAssetsAsync inside the active transaction before
      // commit (protocol/lip-sdk.3.scd, "Host interfaces"; protocol/lip-workspace.7.scd, "Carrying out an
      // operation" step 7). Any failure rolls back the entire transaction.
      if (_assetHandler is not null && plans.Count > 0) {
        List<PackageAssetState> installedStates = [];
        List<PackageAssetState> uninstalledStates = [];
        foreach ((_, PackagePlan plan) in plans) {
          if (installs.Contains(plan)) {
            IReadOnlyList<string> actualFiles = applied.TryGetValue(Fold(plan.Name), out ApplyResult? res)
                ? res.OwnedFiles
                : plan.OwnedFiles;
            installedStates.Add(new PackageAssetState(
                plan.Name, actualFiles, plan.AssetTypes, CloneAssetData(plan.AssetData)));
          } else {
            IReadOnlyList<string> prevFiles = uninstalledByPlan.TryGetValue(plan, out LockedPackage? prev)
                ? prev.Files
                : [];
            uninstalledStates.Add(new PackageAssetState(
                plan.Name, prevFiles, plan.AssetTypes, CloneAssetData(plan.AssetData)));
          }
        }

        IReadOnlyList<FileWrite> finalWrites = await _assetHandler.FinalizeAssetsAsync(
            new AssetFinalizeRequest(workspace.Root, installedStates, uninstalledStates),
            options.CancellationToken);
        foreach (FileWrite fw in finalWrites) {
          options.CancellationToken.ThrowIfCancellationRequested();
          await _installer.WriteJournaledFileAsync(
              workspace.Root, fw.Path, fw.Content, paths, transaction, options.CancellationToken);
        }
      }

      final = final with {
        Packages = [
          .. final.Packages.Select(
              p => applied.TryGetValue(Fold(p.Identity), out ApplyResult? actual)
                  ? p with {
                    Files = [.. actual.OwnedFiles],
                    Overrides = actual.Overrides.Count > 0 ? [.. actual.Overrides] : null,
                  }
                  : p),
        ],
      };
      options.CancellationToken.ThrowIfCancellationRequested();
      // The commit point: the journal records the commit, then the state file moves into
      // place.
      await _lockStore.Stage(workspace.Root, final);
      transaction.Commit();
      _lockStore.CommitStaged(workspace.Root);
    }
    catch (Exception ex) {
      RunTrace.Write("workspace", $"Undoing the changes after {ex.GetType().Name}: {ex.Message}");
      await _ui.PrintWarning(
          (ex is OperationCanceledException ? "Cancelled" : "The operation failed")
          + "; undoing its changes to the workspace.");
      IReadOnlyList<Exception> errors = transaction.Rollback(() => {
        try {
          _lockStore.DiscardStaged(workspace.Root);
        }
        catch (Exception discard) when (discard is IOException or UnauthorizedAccessException) {
          // A staged state file is never read, and the next save replaces it.
          RunTrace.Write("workspace", $"Could not delete the staged state file: {discard}");
        }
      });
      foreach (Exception error in errors) {
        RunTrace.Write("workspace", $"Rollback error: {error}");
        await _ui.PrintWarning(error.Message);
      }

      if (errors.Count > 0) {
        await _ui.PrintWarning(
            "Some changes could not be undone. Stop the server and other programs using the"
            + " workspace; the next install, uninstall or update of this workspace tries again.");
      }

      throw;
    }

    RunTrace.Write("workspace", $"Committed {plans.Count} package changes");

    foreach (Exception error in transaction.Complete()
        .Concat(_lockStore.PruneOverrides(workspace.Root, final))
        .Concat(_localContent.Prune(workspace.Root, final))) {
      RunTrace.Write("workspace", $"Cleanup warning: {error}");
      await _ui.PrintWarning(error.Message);
    }

    return result;
  }

  private static string Files(int count) => count == 1 ? "1 file" : $"{count} files";

  /// Asks the user, through the host, whether the operation installs the game of a version,
  /// built as gameRecord says, replacing the game installed, if any (protocol/lip-workspace.7.scd,
  /// "The game"). Throws GameVersionUnsupportedException, before anything changes, when the host
  /// has no game provider or no confirmer, or the user declines.
  private async Task ConfirmGame(
      Workspace workspace, SemVersion wanted, LockedGame gameRecord, LockedPackage? replaced,
      CancellationToken cancellationToken) {
    SemVersion? current = replaced is not null
        && SemVersion.TryParse(replaced.Version, SemVersionStyles.Strict, out SemVersion? v)
        ? v
        : null;
    string change = current is null
        ? $"install the game {VirtualGame.Id} {wanted}"
        : $"change the game {VirtualGame.Id} from {current} to {wanted}";
    if (_gameProvider is null || _confirmer is null) {
      throw new GameVersionUnsupportedException(
          $"The operation would {change}, but no game provider or confirmer is configured to"
          + " install the game.");
    }

    RunTrace.Write("workspace", $"Asking whether to {change}");
    if (!await _confirmer.ConfirmGameAsync(
        replaced is null ? null : GameOf(workspace.Lock),
        WantedGame(wanted, gameRecord),
        cancellationToken)) {
      throw new GameVersionUnsupportedException(
          $"The packages need the game {VirtualGame.Id} {wanted}"
          + (current is null ? ", which the workspace does not have" : $", not {current}")
          + ", and the game was not to be "
          + (current is null ? "installed" : "changed") + "; nothing changed.");
    }
  }

  /// The game that an operation installs: the build that it records, with its build hint.
  private static GameVersion WantedGame(SemVersion version, LockedGame gameRecord) =>
      VirtualGame.Describe(gameRecord.Build, gameRecord.BuildHint)
      ?? VirtualGame.Describe(VirtualGame.BuildOf(version), gameRecord.BuildHint)!;

  /// The build that a version of the game is installed as (protocol/lip-package.7.scd, "Game
  /// versions"): on the side server, the build of the builds list for the build hint; otherwise,
  /// or when the builds list names none, VirtualGame.BuildOf.
  private static async Task<string> GameBuildOf(
      Workspace workspace, SemVersion version, string hint) {
    if (workspace.Environment.Side == McmodSide.Server) {
      try {
        BedrockServer server = await workspace.Resolver.Server();
        if (server.Build(hint == VirtualGame.LinuxBuild ? GameBuild.Linux : GameBuild.Windows,
            version) is { } build) {
          return build;
        }
      }
      catch (ArchiveUnavailableException ex) {
        RunTrace.Write("workspace", $"No builds list for the build of the game: {ex.Message}");
      }
    }

    return VirtualGame.BuildOf(version);
  }

  /// Asks the host to install a version of the game (protocol/lip-package.7.scd, "The game"), built
  /// as gameRecord says, with the build hint that its source asks for on the side of the
  /// workspace.
  private async Task InstallGame(
      Workspace workspace, Candidate game, LockedGame gameRecord,
      CancellationToken cancellationToken) {
    string hint = VirtualGame.GameBuildHint(
        VirtualGame.BuildHint(game.Source), workspace.Environment.Side);
    RunTrace.Write("workspace", $"Asking the host to install the game {game.Package.Version}"
        + $" (build {gameRecord.Build}" + (hint == "" ? ")" : $", {hint})"));
    await _ui.RunWithProgress(
        $"Installing the game {VirtualGame.Id} {game.Package.Version}",
        progress => _gameProvider!.InstallAsync(
            workspace.Root, WantedGame(game.Package.Version, gameRecord), hint,
            new GameProgressReporter(_ui, progress), cancellationToken));
  }

  /// Bridges IReporter passed to IGameProvider.InstallAsync into IUserInteraction and IProgress.
  private sealed class GameProgressReporter(IUserInteraction ui, IProgress<double> progress)
      : IReporter {
    public void Info(string message) => ui.PrintInfo(message).GetAwaiter().GetResult();

    public void Success(string message) => ui.PrintSuccess(message).GetAwaiter().GetResult();

    public void Warning(string message) => ui.PrintWarning(message).GetAwaiter().GetResult();

    public void Error(string message) => ui.PrintError(message).GetAwaiter().GetResult();

    public void Progress(Progress value) {
      if (value.Total > 0) {
        progress.Report(Math.Clamp((double)value.Current / value.Total, 0, 1));
      } else if (value.Done) {
        progress.Report(1);
      }
    }
  }

  /// Decides which hook commands the operation runs (protocol/lip-workspace.7.scd, "Confirming hook
  /// commands"), asking the user about those of the packages that need a confirmation; the plans
  /// whose hook commands do not run are replaced, in plans and in installs, by plans without
  /// them. Returns, by folded identity, the hooks hash that the new state file records as
  /// confirmed for each package installed.
  private async Task<Dictionary<string, string>> ConfirmHooks(
      Workspace workspace,
      McmodOperationOptions options,
      List<(string Message, PackagePlan Plan)> plans,
      HashSet<PackagePlan> installs) {
    Dictionary<string, string?> recorded = new(StringComparer.Ordinal);
    foreach (LockedPackage package in workspace.Lock.Packages) {
      recorded[Fold(package.Identity)] = package.HooksConfirmed;
    }

    bool Recorded(PackagePlan plan) =>
        recorded.GetValueOrDefault(Fold(plan.Name)) == HooksHash.Of(plan.Hooks);

    // An install asks about every hook command of the package, an uninstall about those it runs.
    List<int> needing = [.. Enumerable.Range(0, plans.Count).Where(i => {
      PackagePlan plan = plans[i].Plan;
      bool runs = installs.Contains(plan) ? HooksHash.HasCommands(plan.Hooks) : plan.RunsHooks;
      return runs && !Recorded(plan);
    })];
    HashSet<int> skipped = [];
    if (options.IgnoreScripts) {
      if (plans.Any(p => p.Plan.RunsHooks)) {
        await _ui.PrintInfo((options.DryRun ? "Dry run: would run" : "Running")
            + " no hook command (--no-hooks, or run_hooks is false).");
      }

      skipped.UnionWith(Enumerable.Range(0, plans.Count));
    } else if (needing.Count > 0 && options.DryRun) {
      string list = string.Join("\n", needing.Select(i => DescribeHooks(plans[i].Plan)));
      await _ui.PrintInfo(
          "Dry run: would ask whether to run the hook commands of these packages, unless you"
          + $" give --yes or --no-hooks:\n{list}");
    } else if (!options.DryRun
        && (needing.Count > 0 || (_confirmer is not null && plans.Any(p => p.Plan.RunsHooks)))) {
      if (needing.Count > 0) {
        string list = string.Join("\n", needing.Select(i => DescribeHooks(plans[i].Plan)));
        await _ui.PrintInfo($"These packages have hook commands that you have not let run:\n{list}");
      }

      bool yes = true;
      if (_confirmer is not null) {
        // The confirmer of the host is asked whenever the operation runs hook commands, also with
        // -y, which it answers itself, and when no package needs a confirmation
        // (protocol/lip-sdk.3.scd, "Host interfaces"). The plan that the user confirmed
        // (McmodOperationOptions.Confirmed) leaves nothing to ask.
        List<HookConfirmation> asked = options.Confirmed
            ? []
            : [.. needing.Select(i => Confirmation(plans[i].Plan, installs))];
        bool answer = await _confirmer.ConfirmHooksAsync(asked, options.CancellationToken);
        yes = answer || options.AssumeYes || options.Confirmed;
      } else if (!options.AssumeYes && !options.Confirmed) {
        try {
          // A user interaction that returns no answer cannot ask.
          string? answer = await _ui.Ask("yes to run these hook commands");
          yes = answer is null || GameSetup.IsYes(answer);
        }
        catch (CannotAskException) {
          // Without a terminal, lip follows run_hooks, which is true here.
          RunTrace.Write("workspace", "cannot ask about the hook commands; running them");
        }
      }

      if (!yes && needing.Count > 0) {
        await _ui.PrintWarning("lip does not run the hook commands of these packages.");
        skipped.UnionWith(needing);
      }
    }

    Dictionary<string, string> confirmed = new(StringComparer.Ordinal);
    for (int i = 0; i < plans.Count; i++) {
      PackagePlan plan = plans[i].Plan;
      bool install = installs.Contains(plan);
      if (install && HooksHash.HasCommands(plan.Hooks)
          && (Recorded(plan) || (!skipped.Contains(i) && !options.DryRun))) {
        confirmed[Fold(plan.Name)] = HooksHash.Of(plan.Hooks);
      }

      if (skipped.Contains(i) && plan.RunsHooks) {
        PackagePlan without = plan with { Steps = [.. plan.Steps.Where(s => s is not ScriptStep)] };
        plans[i] = (plans[i].Message, without);
        if (install) {
          installs.Remove(plan);
          installs.Add(without);
        }
      }
    }

    return confirmed;
  }

  /// A package that needs a confirmation, as the confirmer of the host is asked about it: for an
  /// install, every hook command of the package; for an uninstall, those it runs.
  private static HookConfirmation Confirmation(PackagePlan plan, HashSet<PackagePlan> installs) {
    bool uninstall = !installs.Contains(plan);
    List<string> commands = [];
    foreach ((string stage, IReadOnlyList<string> stageCommands) in new[] {
      ("pre_install", plan.Hooks.PreInstall), ("post_install", plan.Hooks.PostInstall),
      ("pre_uninstall", plan.Hooks.PreUninstall), ("post_uninstall", plan.Hooks.PostUninstall),
    }) {
      if (!uninstall || stage.EndsWith("uninstall", StringComparison.Ordinal)) {
        commands.AddRange(stageCommands.Select(c => $"{stage}: {c}"));
      }
    }

    return new HookConfirmation(plan.Name, plan.Version, uninstall, commands);
  }

  /// A package and its hook commands, for the question whether to run them.
  private static string DescribeHooks(PackagePlan plan) {
    List<string> lines = [$"  {plan.Name}:"];
    foreach ((string stage, IReadOnlyList<string> commands) in new[] {
      ("pre_install", plan.Hooks.PreInstall), ("post_install", plan.Hooks.PostInstall),
      ("pre_uninstall", plan.Hooks.PreUninstall), ("post_uninstall", plan.Hooks.PostUninstall),
    }) {
      lines.AddRange(commands.Select(c => $"    {stage}: {c}"));
    }

    return string.Join("\n", lines);
  }

  /// A candidate to install, with the source the state file records for it: for a content
  /// package with LocalStore bytes, the file below .lip/local that holds its archive, whose bytes
  /// are added to archives to be written there (protocol/lip-workspace.7.scd, "Content packages"), or,
  /// when the candidate is the installed package resolved for a dependency, the source recorded for
  /// it.
  private Candidate ContentSource(
      Workspace workspace, Candidate candidate, List<ArchiveHandle> archives) {
    if (_localContent.Holds(workspace.Root, candidate.Source)) {
      return candidate;
    }

    if (candidate.Archive.Content is byte[] archive) {
      archives.Add(candidate.Archive);
      return candidate with {
        Source = Ref.FromFile(_localContent.PathOf(workspace.Root, archive)),
      };
    }

    if (candidate.Archive.StoredContent is var (_, hash)) {
      archives.Add(candidate.Archive);
      return candidate with {
        Source = Ref.FromFile(_localContent.PathOfHash(workspace.Root, hash)),
      };
    }

    if (!InternalPackages.IsContent(candidate.Package.Id)) {
      return candidate;
    }

    return candidate.Source.Kind == RefKind.Spec
        && workspace.Lock.Packages.FirstOrDefault(
            p => SameIdentity(p.Identity, candidate.Package.Identity)) is { } installed
        ? candidate with { Source = ParseRecordedSource(installed) }
        : candidate;
  }

  /// The entry of the state file of a candidate installed; with role variants, its manifest
  /// names the file its package file was read from (protocol/state.json.5.scd, "The origin of a
  /// package file").
  private static LockedPackage Locked(
      Workspace workspace, Candidate candidate, bool isExplicit, IReadOnlyList<string> files,
      IReadOnlyDictionary<string, JsonElement>? assetData = null) => new() {
        Manifest = workspace.RoleVariants && ReadFrom(candidate) is bool fromToothJson
            ? RoleVariants.Marked(candidate.Package.Manifest, fromToothJson)
            : candidate.Package.Manifest,
        Variant = candidate.Package.Variant,
        Explicit = isExplicit,
        Ref = candidate.Source.ToString(),
        Commit = CommitOf(candidate),
        Files = [.. files],
        AssetData = CloneAssetData(assetData),
      };

  private InstallContext Context(
      Workspace workspace,
      McmodOperationOptions options,
      FileOwners owners,
      IReadOnlySet<string>? overridableOwners = null) {
    return new InstallContext(
        workspace.Root,
        workspace.Environment,
        workspace.Lock,
        options.DryRun,
        overridableOwners,
        _profile.ProtectedDirs) { Owners = owners };
  }

  /// The state file of an operation that installs no game, which keeps the game that the state
  /// file records, or its absence, whatever game the host reports (protocol/state.json.5.scd,
  /// "game"; protocol/lip-workspace.7.scd, "The game").
  private static LockFile WithRecordedGame(Workspace workspace, LockFile lockFile) {
    IEnumerable<LockedPackage> packages = lockFile.Packages.Where(p => !VirtualGame.Is(p.Id));
    return lockFile with {
      Packages = [
        .. workspace.RecordedGame is { } game ? packages.Prepend(game) : packages,
      ],
      Game = workspace.RecordedGameBuild,
    };
  }

  /// The state file with the given packages and the environment, once known.
  private static LockFile LockWith(Workspace workspace, List<LockedPackage> packages) {
    return workspace.Lock with {
      Side = workspace.Environment.Side.ToSpecString(),
      Platform = workspace.Environment.Platform,
      Packages = [.. packages],
    };
  }

  #endregion

  #region Installed packages

  /// Rebuilds an installed package from the state file (protocol/lip-workspace.7.scd, "Operations",
  /// "Reinstalling"): with the package file the state file records, and the archive of the
  /// commit it records for a remote repository, otherwise the archive its source names now,
  /// opened when first needed. Fails when it is no candidate in the environment, e.g. when its
  /// package file has no entry for it (protocol/lip-workspace.7.scd, "Valid states").
  private Candidate PinnedCandidate(Workspace workspace, LockedPackage package) {
    string folded = Fold(package.Identity);
    if (workspace.Index.Rebuilt(folded) is { } known) {
      return known;
    }

    return workspace.Index.Remember(folded, Rebuild(workspace, package));
  }

  private Candidate Rebuild(Workspace workspace, LockedPackage package) {
    // The game has no files: it is planned as the game version of its build that satisfies the
    // most ranges.
    if (VirtualGame.Is(package.Id)
        && SemVersion.TryParse(package.Version, SemVersionStyles.Strict, out _)) {
      return Resolver.GameCandidate(
          PlannedGameVersion(workspace.Lock, package), ParseRecordedSource(package),
          workspace.Environment);
    }

    try {
      Package rebuilt = new(
          package.Id,
          package.Variant,
          SemVersion.Parse(package.Version, SemVersionStyles.Strict),
          McmodInstaller.LockedEntry(package, workspace.Environment)) {
        Manifest = package.Manifest,
      };
      Ref source = ParseRecordedSource(package);
      // The game and packages resolved via ISourceProvider have no git commit.
      bool server = VirtualGame.Is(source);
      bool provided = source.Kind == RefKind.Spec && _sourceProvider is not null
          && _sourceProvider.HandlesLocation(source.Target);
      if (source.Kind == RefKind.Spec && package.Commit is null && !server && !provided) {
        throw new LockFormatException(
            $"The entry of '{package.Identity}' has no \"commit\" field, which every package"
            + $" from a remote repository ({source}) must have.");
      }

      string key = $"{package.Ref} (installed)";
      ArchiveHandle archive = new(
          key,
          server ? VirtualGame.Archive(rebuilt.Version).Source
          : provided ? new DeferredSource(async () => {
            ProvidedPackage pkg = await _sourceProvider!.ReadPackageAsync(
                new SourceQuery(
                    source.Target,
                    source.Variant,
                    workspace.Environment.Side.ToSpecString(),
                    workspace.Environment.Platform,
                    GameOf(workspace.Lock)),
                rebuilt.Version.ToString(),
                OperationScope.Token);
            return new Lip.Sdk.Internal.Sources.ProvidedPackageSource(pkg.Manifest, pkg.Archive);
          })
          : new DeferredSource(async () => (source.Kind == RefKind.Spec
              ? await _archiveProvider.OpenCommit(source.Target, package.Commit!)
              : await _archiveProvider.Open(source.WithVariant(""))).Source),
          source.Kind == RefKind.Spec && !server && !provided ? package.Commit : null);
      LazyOrigin? origin = workspace.Origins?.GetValueOrDefault(Fold(package.Identity));
      return Candidate.Create(rebuilt, archive, source, _archiveProvider) with {
        Installed = true,
        RecordedSource = source,
        // As far as it is known now; Origin tells the rest when a decision needs it.
        FromToothJson = origin?.Known == PackageOrigin.ToothJson
            || (origin is null && RoleVariants.RecordsToothJson(package.Manifest)),
        Origin = origin,
      };
    }
    catch (Exception ex) when (ex is McmodInstallException or PackageFormatException
        or LockFormatException or FormatException or ArgumentException
        or InvalidOperationException) {
      throw new LipException(
          ErrorCodes.PkgInvalidState,
          $"Cannot use the installed package '{InternalPackages.Display(package.Identity)}' as"
          + " the state file"
          + $" {WorkspaceFile} records it, in the environment"
          + $" ({workspace.Environment.Side.ToSpecString()}, {workspace.Environment.Platform})."
          // A LockFormatException already says what to do.
          + (ex is LockFormatException ? "" : " If the file was edited by hand, undo the edit."),
          ex);
    }
  }

  /// The source an entry of the state file records.
  private static Ref ParseRecordedSource(LockedPackage package) {
    try {
      return Ref.Parse(package.Ref, allowFile: true);
    }
    catch (FormatException ex) {
      throw new LockFormatException(
          $"The state file {WorkspaceFile} records \"{package.Ref}\" in the \"ref\" field"
          + $" of package '{package.Identity}', which is not a valid package source. If the file"
          + " was edited by hand, undo the edit.",
          ex);
    }
  }

  /// Matches an uninstall argument (protocol/lip-uninstall.1.scd): an identity (ignoring ASCII case),
  /// or else the source, with the locations compared ignoring ASCII case; an argument without a
  /// variant matches every variant, and one without a ref every ref.
  private List<LockedPackage> MatchInstalled(Workspace workspace, string argument) {
    LockFile lockFile = workspace.Lock;
    // An identity as it is shown, without levimc.internal/, names the package too
    // (protocol/lip-uninstall.1.scd).
    List<LockedPackage> byIdentity = [
      .. lockFile.Packages.Where(p => SameIdentity(p.Identity, argument)
          || SameIdentity(InternalPackages.Display(p.Identity), argument)),
    ];
    if (byIdentity.Count > 0) {
      return byIdentity;
    }

    Ref wanted = PackageArguments.Parse(argument, workspace.Root, _fs).Ref;
    bool hasVariant = wanted.Variant != "";
    return [
      .. lockFile.Packages.Where(p =>
          Ref.TryParse(p.Ref, allowFile: true, out Ref? source, out _)
          && source.Kind == wanted.Kind
          && PackageNames.AreEqual(source.Target, wanted.Target)
          && (!hasVariant || source.Variant == wanted.Variant)
          && (wanted.GitRef is null || source.GitRef == wanted.GitRef)),
    ];
  }

  #endregion

  private static List<string> ExplicitIdentities(LockFile lockFile) =>
      [.. lockFile.Packages.Where(p => p.Explicit).Select(p => p.Identity)];

  /// Whether a candidate is the installed package (protocol/lip-workspace.7.scd, "Operations"): same
  /// identity, version and commit.
  /// For the game, whether the candidate is a game version of the game installed, of its build.
  private static bool IsSamePackage(LockFile lockFile, LockedPackage package, Candidate candidate) =>
      SameIdentity(package.Identity, candidate.Package.Identity)
      && (VirtualGame.Is(package.Id)
          ? IsGameVersionOf(lockFile, package, candidate.Package.Version)
            && Ref.TryParse(package.Ref, out Ref? recorded, out _)
            && BuildOfGame(recorded) == BuildOfGame(candidate.Source)
          : package.Version == candidate.Package.Version.ToString()
            && string.Equals(package.Commit, CommitOf(candidate), StringComparison.OrdinalIgnoreCase));

  /// Whether a version is a game version of the game in memory (protocol/lip-package.7.scd, "Game
  /// versions"): the release or the patch of the build that the lock records, or, without one,
  /// the version of its package, the release.
  private static bool IsGameVersionOf(LockFile lockFile, LockedPackage game, SemVersion version) =>
      lockFile.Game is { } record && VirtualGame.IsBuild(record.Build)
          ? VirtualGame.IsGameVersionOf(record.Build, version)
          : SemVersion.TryParse(game.Version, SemVersionStyles.Strict, out SemVersion? release)
            && release.Equals(version);

  /// The version that an operation plans the game installed as (protocol/lip-package.7.scd, "Game
  /// versions"): the patch of its build when it has one, which satisfies what its release
  /// satisfies (VirtualGame.Satisfies), otherwise its release, the version of the package of
  /// the game in memory.
  private static SemVersion PlannedGameVersion(LockFile lockFile, LockedPackage game) {
    SemVersion release = SemVersion.Parse(game.Version, SemVersionStyles.Strict);
    return lockFile.Game is { } record && VirtualGame.GameVersions(record.Build) is var (r, patch)
        && r.Equals(release) && patch is not null
        ? patch
        : release;
  }

  /// Whether two candidates are the same package: same identity, version and commit, and for
  /// the game, the same build.
  private static bool IsSameCandidate(Candidate a, Candidate b) =>
      SameIdentity(a.Package.Identity, b.Package.Identity)
      && a.Package.Version == b.Package.Version
      && string.Equals(CommitOf(a), CommitOf(b), StringComparison.OrdinalIgnoreCase)
      && (!VirtualGame.Is(a.Package.Id) || BuildOfGame(a.Source) == BuildOfGame(b.Source));

  /// The build of the game that a source of it names: "linux", or "windows" for "" and
  /// "windows" (protocol/lip-package.7.scd, "The game"). An instance has only "".
  private static string BuildOfGame(Ref source) =>
      VirtualGame.GameBuildHint(VirtualGame.BuildHint(source), McmodSide.Server);

  /// The commit of a candidate from a remote repository (lowercase hex), or null.
  private static string? CommitOf(Candidate candidate) =>
      candidate.Source.Kind == RefKind.Spec ? candidate.Archive.Commit?.ToLowerInvariant() : null;

  private static bool SameIdentity(string a, string b) => PackageNames.AreEqual(a, b);

  private static string Fold(string identity) => PackageNames.Fold(identity);

  private sealed record Workspace(
      string Root,
      LockFile Lock,
      LipEnvironment Environment,
      Resolver Resolver,
      GraphSolver Solver) {
    public InstalledIndex Index { get; } = new(Lock.Packages);

    /// Whether the role variants of the workspaces of the client apply (RoleVariantsOn).
    public bool RoleVariants { get; init; }

    /// The game that the state file records, which Lock, with the game that the host reports,
    /// may not have (WithInstalledGame); null when it records none.
    public LockedPackage? RecordedGame { get; init; }

    /// LockFile.Game of the state file, as RecordedGame.
    public LockedGame? RecordedGameBuild { get; init; }

    /// With role variants, the origin of each installed package, by folded identity.
    public IReadOnlyDictionary<string, LazyOrigin>? Origins { get; init; }
  }

  /// The new package set in installation order, the folded identities of its explicitly
  /// installed members, why a member is not the newest version its requirement accepts, and
  /// the folded identities of packages each member is allowed to override.
  private sealed record SetPlan(
      IReadOnlyList<Candidate> Members,
      HashSet<string> Explicit,
      IReadOnlyDictionary<string, string> Notes,
      IReadOnlyDictionary<string, HashSet<string>> OverridableOwners) {
    /// Whether an uninstall decided the set from the recorded state alone, whose records stay
    /// as they are.
    public bool AsRecorded { get; init; }
  }
}
