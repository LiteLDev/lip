using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod.Install;
using Lip.Sdk.Internal.Mcmod.Resolution;
using Lip.Sdk.Internal.Storage;
using Semver;

namespace Lip.Sdk.Internal.Mcmod;

/// The build of a game (protocol/lip-setup.1.scd, "Terms").
internal enum GameBuild {
  Windows,
  Linux,
}

/// What lip setup sets up (protocol/lip-setup.1.scd): the game version, the build, and the loader:
/// none when Loader is false; otherwise LeviLamina of LoaderVersion, or, when that is null, of the
/// loader for the game that the file of LeviLamina in the catalogue tells. Without a game
/// version, the game is chosen as protocol/lip-setup.1.scd, "The game version" defines: the newest
/// game of the build without a loader, otherwise the newest game that the loader is for.
internal sealed record McmodSetupRequest(
    SemVersion? Game, GameBuild Build, bool Loader, SemVersion? LoaderVersion = null);

/// A version of the game that the builds list names, and whether it has a build for each build
/// of the game (protocol/lip-tui.1.scd, "Server setup").
internal sealed record ServerGame(SemVersion Version, bool Windows, bool Linux) {
  /// Whether the version has a build of the game of the build.
  public bool Has(GameBuild build) => build == GameBuild.Linux ? Linux : Windows;
}

/// A pack (protocol/lip-install.1.scd, "Setting up"): a package argument of lip install or lip
/// update whose first candidate is a modpack, with that candidate, its server dependency and its
/// loader dependency, null when it has none.
internal sealed record PackDeclaration(
    string Argument,
    Candidate Candidate,
    PackageDependency ServerDep,
    PackageDependency? LoaderDep);

/// The game and the loader of a workspace (protocol/lip-setup.1.scd, "Terms").
internal static class GameSetup {
  /// The loader source.
  public const string LoaderRepository = "github.com/LiteLDev/LeviLamina";

  /// The license of the game (protocol/lip-setup.1.scd, "The license").
  public const string EulaUrl = "https://www.minecraft.net/eula";

  public const string PrivacyPolicyUrl = "https://go.microsoft.com/fwlink/?LinkId=521839";

  /// How a dry run says that the setup would ask the user to accept the license.
  public const string EulaDryRunMessage = "Dry run: would ask you to accept the Minecraft EULA";

  /// The game: the installed package of the server source, whatever its variant.
  public static LockedPackage? Game(LockFile? lockFile) =>
      lockFile?.Packages.FirstOrDefault(p => VirtualGame.Is(p.Id));

  /// The loader: the installed package of the loader source.
  public static LockedPackage? Loader(LockFile? lockFile) =>
      lockFile?.Packages.FirstOrDefault(p => IsLoaderRepository(p.Id));

  /// The build of a game: linux for the variant "linux", windows otherwise.
  public static GameBuild BuildOf(LockedPackage game) =>
      Ref.TryParse(game.Ref, out Ref? source, out _)
          && VirtualGame.BuildHint(source) == VirtualGame.LinuxBuild
          ? GameBuild.Linux
          : GameBuild.Windows;

  /// The name of a build, as --build takes it.
  public static string Name(GameBuild build) => build == GameBuild.Linux ? "linux" : "windows";

  public static bool IsLoaderRepository(string repository) =>
      PackageNames.AreEqual(repository, LoaderRepository);

  /// The source of the game request (protocol/lip-setup.1.scd, "Setting up"):
  /// github.com/LiteLDev/minecraft, the Windows server, or github.com/LiteLDev/minecraft#linux;
  /// without a version, the same source without its ref.
  public static Ref GameSource(GameBuild build, SemVersion? version) => VirtualGame.SourceOf(
      build == GameBuild.Linux ? VirtualGame.LinuxBuild : "", version?.ToString());

  /// The source of the loader request; without a version, the loader source.
  public static Ref LoaderSource(SemVersion? version) =>
      Ref.Parse(LoaderRepository + (version is null ? "" : $"@{version}"), allowFile: false);

  /// The dependency on the server source of a modpack, which makes it a pack
  /// (protocol/lip-install.1.scd, "Setting up"); null for a package that is no modpack. A modpack
  /// without one fails: it names no game.
  public static PackageDependency? PackDependency(Candidate candidate) {
    if (!candidate.Package.Entry.Modpack) {
      return null;
    }

    return ServerDependency(candidate) ?? throw new LipException(
        ErrorCodes.NotAModpack,
        $"{PackageDisplay.NameAndVersion(candidate)} is a modpack ('{DependencyKinds.Modpack}')"
        + $" but does not depend on {VirtualGame.Id}: a modpack names the game it is"
        + " for.");
  }

  /// The dependency of a package on the server source, or null when it has none
  /// (protocol/lip-install.1.scd, "Setting up").
  public static PackageDependency? ServerDependency(Candidate candidate) =>
      candidate.Package.Entry.Dependencies
          .FirstOrDefault(d => d.Source.Kind == RefKind.Spec
              && VirtualGame.Is(d.Source.Target));

  /// The dependency of a package on the loader source without a variant, or null when it has none
  /// (protocol/lip-install.1.scd, "Setting up").
  public static PackageDependency? LoaderDependency(Candidate candidate) =>
      candidate.Package.Entry.Dependencies
          .FirstOrDefault(d => d.Source.Kind == RefKind.Spec
              && IsLoaderRepository(d.Source.Target)
              && d.Source.Variant == "");

  /// Whether a pack with these dependencies needs a setup to be updated: the workspace has a
  /// game, and the game or the loader does not satisfy them (protocol/lip-update.1.scd, "Updating a
  /// pack").
  public static bool PackNeedsSetup(
      LockFile lockFile, PackageDependency serverDep, PackageDependency? loaderDep) {
    if (Game(lockFile) is not { } game) {
      return false;
    }

    GameBuild build = VirtualGame.BuildHint(serverDep.Source) == VirtualGame.LinuxBuild
        ? GameBuild.Linux
        : GameBuild.Windows;
    if (build != BuildOf(game) || !VirtualGame.Satisfies(serverDep.Range, Version(game))) {
      return true;
    }

    return loaderDep is not null && (Loader(lockFile) is not { } loader
        || !loaderDep.Range.IsSatisfiedBy(Version(loader)));

    static SemVersion Version(LockedPackage package) =>
        SemVersion.Parse(package.Version, SemVersionStyles.Strict);
  }

  /// The range of the dependency of a package of the loader on the server source, or null when
  /// it has none.
  public static VersionRange? GameRange(Candidate loader) =>
      ServerDependency(loader)?.Range;

  /// Whether a package of the loader fits a game version (protocol/lip-setup.1.scd, "Terms").
  public static bool Fits(Candidate loader, SemVersion game) =>
      GameRange(loader) is { } range && VirtualGame.Satisfies(range, game);

  /// Whether an answer to a question of lip setup is yes.
  public static bool IsYes(string? answer) =>
      answer?.Trim().ToLowerInvariant() is "y" or "yes";
}

/// lip setup (protocol/lip-setup.1.scd), and lip install carried out as it
/// (protocol/lip-install.1.scd, "Setting up").
internal partial class McmodService {
  /// lip setup (protocol/lip-setup.1.scd), optionally with extra requests.
  public async Task<OperationResult> Setup(
      McmodSetupRequest request, McmodOperationOptions options) =>
      await Setup(request, [], options);

  public Task<OperationResult> Setup(
      McmodSetupRequest request, IReadOnlyList<string> extraRequests, McmodOperationOptions options) =>
      Prepared(options, () => SetupCore(request, extraRequests, options));

  private async Task<OperationResult> SetupCore(
      McmodSetupRequest request, IReadOnlyList<string> extraRequests, McmodOperationOptions options) {
    RecordedManifests.Begin();
    using WorkspaceMutex? mutex = await BeginOperation(options);
    Workspace workspace = await OpenWorkspace(options);
    List<(string Argument, PackageRequest Request)> others = LocalInstallRequests(workspace, [
      .. extraRequests.Select(arg => (arg, PackageArguments.Parse(arg, workspace.Root, _fs))),
    ]);
    using IDisposable? ahead = ReadAhead(workspace, [
      .. request is { Loader: true, LoaderVersion: { } loader, Build: GameBuild.Windows }
          ? [new PackageRequest(GameSetup.LoaderSource(loader), null)]
          : Array.Empty<PackageRequest>(),
      .. others.Select(o => o.Request),
    ], least: 1);
    return await SetUp(workspace, await WithGame(workspace, request), others, options);
  }

  public async Task<SetupPlan> PlanSetup(
      McmodSetupRequest request, IReadOnlyList<string> extraRequests, McmodOperationOptions options) {
    System.Runtime.CompilerServices.StrongBox<IReadOnlyList<PlannedPackage>?> planned = new();
    _planned.Value = planned;
    OperationResult result;
    try {
      result = await Setup(request, extraRequests, options with { DryRun = true });
    }
    finally {
      _planned.Value = null;
    }

    IReadOnlyList<string> leftOut = result.LeftOut?.Identities ?? [];
    return new SetupPlan(planned.Value ?? [], leftOut);
  }

  /// The setup with its game version: that of the request, or else the one that
  /// protocol/lip-setup.1.scd, "The game version" chooses.
  private async Task<McmodSetupRequest> WithGame(Workspace workspace, McmodSetupRequest request) {
    if (request.Game is not null) {
      return request;
    }

    if (request.Build == GameBuild.Linux && request.Loader) {
      throw LinuxLoader();
    }

    if (!request.Loader) {
      Ref gameSource = GameSource(request.Build, null);
      Candidate game = await FirstCandidate(
          workspace, PackageDisplay.Name(gameSource), new PackageRequest(gameSource, null));
      return request with { Game = game.Package.Version };
    }

    (SemVersion gameVersion, SemVersion loaderVersion) = request.LoaderVersion is { } version
        ? await GameForLoader(
            workspace, request.Build, PackageDisplay.Name(GameSetup.LoaderSource(version)),
            GameSetup.LoaderSource(version))
        : await NewestLoaderAndGame(workspace, request.Build);
    return request with { Game = gameVersion, LoaderVersion = loaderVersion };
  }

  /// The versions of LeviLamina for the games, as the file of LeviLamina in the catalogue tells
  /// (protocol/lip-setup.1.scd, "The loader"). Fails when the file cannot be read: lip then cannot
  /// choose a version of LeviLamina, which the user may name instead.
  private async Task<LoaderSupport> ReadLoaderSupport() {
    try {
      return await _readLoaderSupport(OperationScope.Token);
    }
    catch (LipException ex) when (ex.Code == ErrorCodes.FetchLoaderDb) {
      throw;
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      throw new LipException(
          ErrorCodes.FetchLoaderDb,
          "Cannot choose the version of LeviLamina because the loader index"
          + $" ({LoaderSupport.LoaderIndexUrl}) cannot be read:"
          + $" {ex.Message} Specify the loader version explicitly or try again later.",
          ex);
    }
  }

  /// The versions of LeviLamina of the file of LeviLamina that a setup may request, as it
  /// lists them: those that are versions.
  private static IEnumerable<SemVersion> Loaders(IEnumerable<string> versions) =>
      versions.Select(v => SemVersion.TryParse(v, SemVersionStyles.Strict, out SemVersion? version)
              ? version
              : null)
          .OfType<SemVersion>();

  /// The game and the loader of a setup with the loader levilamina and without a game version
  /// (protocol/lip-setup.1.scd, "The game version"): the first pair found by searching the versions
  /// of LeviLamina of its file in the catalogue, those that are not prereleases first, each from
  /// the newest, and, for each, the games of the build, from the first candidate, that it is for.
  private async Task<(SemVersion Game, SemVersion Loader)> NewestLoaderAndGame(
      Workspace workspace, GameBuild build) {
    LoaderSupport support = await ReadLoaderSupport();
    List<SemVersion> games = [];
    await foreach (Candidate game in workspace.Resolver.ResolveLazy(
        GameSource(build, null), null, workspace.Environment)) {
      games.Add(game.Package.Version);
    }

    foreach (SemVersion loader in Loaders(support.Versions)) {
      foreach (SemVersion game in games) {
        if (support.IsFor(loader.ToString(), game)) {
          return (game, loader);
        }
      }
    }

    throw new LipException(
        ErrorCodes.LoaderNoCompatibleVersion,
        $"No version of LeviLamina listed in the catalogue supports a game of the server"
        + $" {VirtualGame.Id}" + (build == GameBuild.Linux ? " for Linux" : "") + ".");
  }

  /// The game for a loader without a game version: the newest game that the first candidate of
  /// the loader source fits, with the version of that candidate (protocol/lip-setup.1.scd, "The
  /// game version", protocol/lip-install.1.scd, "Setting up"). instead names what the user may run
  /// instead when the loader names no game.
  private async Task<(SemVersion Game, SemVersion Loader)> GameForLoader(
      Workspace workspace, GameBuild build, string argument, Ref loaderSource) {
    ReadServerAhead(workspace);
    Candidate candidate = await FirstCandidate(
        workspace, argument, new PackageRequest(loaderSource, null));
    VersionRange range = GameSetup.GameRange(candidate)
        ?? throw new LipException(
            ErrorCodes.PkgGameVersionUnsupported,
            $"{PackageDisplay.NameAndVersion(candidate)} does not declare a dependency on"
            + $" {VirtualGame.Id}, so a compatible game version cannot be inferred automatically.");
    Candidate? gameCandidate = await FirstOrDefault(workspace.Resolver.ResolveLazy(
        GameSource(build, null), range, workspace.Environment));
    if (gameCandidate is null) {
      throw new LipException(
          ErrorCodes.PkgGameVersionUnsupported,
          $"{PackageDisplay.NameAndVersion(candidate)} requires game {range}, which"
          + $" {VirtualGame.Id} does not have"
          + (build == GameBuild.Linux ? " for Linux" : "") + ".");
    }

    return (gameCandidate.Package.Version, candidate.Package.Version);
  }

  /// LeviLamina has no Linux build (protocol/lip-setup.1.scd, "Setting up").
  private static LipException LinuxLoader() => new(
      ErrorCodes.LoaderNoCompatibleVersion,
      "LeviLamina has no Linux build, so the Linux server cannot have it. Set up the Windows"
      + " server (--build windows, which lip runs through Wine off Windows), or the Linux"
      + " server without a loader (leave out --loader).");

  /// The versions of the game that the builds list names, as the interface offers them for a new
  /// server (protocol/lip-tui.1.scd, "Server setup"): the versions that are not of one build only,
  /// from highest to lowest, then the others, from highest to lowest. Throws
  /// ArchiveUnavailableException when the builds list cannot be obtained.
  public async Task<IReadOnlyList<ServerGame>> GameVersions() {
    BedrockServer server = await CreateResolver().Server();
    return [
      .. server.ReleaseVersions.Concat(server.Versions.Where(v => v.IsPrerelease))
          .Select(v => new ServerGame(
              v, server.HasBuild(GameBuild.Windows, v), server.HasBuild(GameBuild.Linux, v))),
    ];
  }

  /// The versions of LeviLamina that fit a game version (protocol/lip-tui.1.scd, "Server setup"):
  /// the versions of LeviLamina for it that the file of LeviLamina in the catalogue tells,
  /// those that are not prereleases first, each in the order of the file, the newest first.
  /// Throws CatalogUnavailableException when that file cannot be read.
  public async Task<IReadOnlyList<SemVersion>> LoaderVersions(
      SemVersion game, CancellationToken cancellationToken = default) {
    LoaderSupport support = await _readLoaderSupport(cancellationToken);
    return [.. Loaders(support.VersionsFor(game))];
  }

  /// The setup that lip install or lip update carries out for a pack (protocol/lip-install.1.scd,
  /// "Setting up"): the build that its server dependency selects; without a loader dependency,
  /// the newest game of that build that satisfies its server dependency, and no loader;
  /// otherwise the first loader that satisfies its loader dependency, searched from the first,
  /// with the newest such game that it fits.
  private async Task<McmodSetupRequest> SetupFromPack(Workspace workspace, PackDeclaration pack) {
    string name = PackageDisplay.NameAndVersion(pack.Candidate);
    string variant = pack.ServerDep.Source.Variant;
    if (variant is not ("" or "windows" or VirtualGame.LinuxBuild)) {
      throw new LipException(
          ErrorCodes.PkgInvalidPackage,
          $"{name} depends on variant '{variant}' of the server, which has none: its variants"
          + $" are {VirtualGame.Id} (the Windows server, also #windows) and"
          + $" {VirtualGame.Id}#{VirtualGame.LinuxBuild}.");
    }

    GameBuild build = variant == VirtualGame.LinuxBuild ? GameBuild.Linux : GameBuild.Windows;
    List<string> needs = [$"{name} needs the game {pack.ServerDep.Range}"];
    IVersionConstraint? gameRange = AllVersionConstraints.Of(
        new[] { pack.ServerDep.Range }.OfType<VersionRange>());
    Ref gameSource = GameSource(build, null);
    string noGame = $"No game of the server {VirtualGame.Id}"
        + (build == GameBuild.Linux ? " for Linux" : "") + $" satisfies it: {needs[0]}.";

    if (pack.LoaderDep is null) {
      Candidate? gameCandidate = await FirstOrDefault(workspace.Resolver.ResolveLazy(
          gameSource, gameRange, workspace.Environment));
      return gameCandidate is null
          ? throw new LipException(ErrorCodes.PkgGameVersionUnsupported, noGame)
          : new McmodSetupRequest(gameCandidate.Package.Version, build, Loader: false);
    }

    if (build == GameBuild.Linux) {
      throw LinuxLoader();
    }

    List<Candidate> matchingGames = [];
    await foreach (Candidate gameCandidate in workspace.Resolver.ResolveLazy(
        gameSource, gameRange, workspace.Environment)) {
      matchingGames.Add(gameCandidate);
    }

    if (matchingGames.Count == 0) {
      throw new LipException(ErrorCodes.PkgGameVersionUnsupported, noGame);
    }

    IVersionConstraint? loaderRange = AllVersionConstraints.Of(
        new[] { pack.LoaderDep.Range }.OfType<VersionRange>());
    // The search may pass several versions of the loader: the next few are read ahead.
    using IDisposable? ahead = ReadsAhead ? workspace.Resolver.BeginSpeculation() : null;
    if (ahead is not null) {
      workspace.Resolver.PrefetchVersions(GameSetup.LoaderRepository, loaderRange, 4);
    }

    await foreach (Candidate loaderCandidate in workspace.Resolver.ResolveLazy(
        GameSetup.LoaderSource(null), loaderRange, workspace.Environment)) {
      VersionRange? loaderGameRange = GameSetup.GameRange(loaderCandidate);
      if (loaderGameRange is null) {
        continue;
      }

      Candidate? matchedGame = matchingGames.FirstOrDefault(
          g => VirtualGame.Satisfies(loaderGameRange, g.Package.Version));
      if (matchedGame is not null) {
        return new McmodSetupRequest(
            matchedGame.Package.Version, build, Loader: true, loaderCandidate.Package.Version);
      }
    }

    needs.Add($"{name} needs {GameSetup.LoaderRepository} {pack.LoaderDep.Range}");
    throw new LipException(
        ErrorCodes.LoaderNoCompatibleVersion,
        $"No combination of the game {VirtualGame.Id} and the loader"
        + $" {GameSetup.LoaderRepository} satisfies them all: " + string.Join("; ", needs) + ".");
  }

  /// Carries out a setup (protocol/lip-setup.1.scd, "Setting up") with the requests of the other
  /// package arguments of lip install, if any. For lip update (protocol/lip-update.1.scd, "Updating
  /// a pack"), updated holds the identities of the packages that others request again: they may
  /// be installed already, are chosen again, and are not kept packages.
  private async Task<OperationResult> SetUp(
      Workspace workspace,
      McmodSetupRequest request,
      List<(string Argument, PackageRequest Request)> others,
      McmodOperationOptions options,
      List<string>? updated = null) {
    if (request.Build == GameBuild.Linux && request.Loader) {
      throw LinuxLoader();
    }

    Ref gameSource = GameSource(
        request.Build,
        request.Game
            ?? throw new ArgumentException("The setup has no game version.", nameof(request)));
    using (ReadAhead(workspace, [
      .. request is { Loader: true, LoaderVersion: { } wanted }
          ? [new PackageRequest(GameSetup.LoaderSource(wanted), null)]
          : Array.Empty<PackageRequest>(),
      .. others.Select(o => o.Request),
    ], least: 1)) {
      return await SetUpWith(workspace, request, gameSource, others, options, updated);
    }
  }

  /// Starts downloading the builds list of the server, which the setup needs next.
  private void ReadServerAhead(Workspace workspace) {
    if (ReadsAhead && workspace.Environment.Side == McmodSide.Server) {
      OperationScope.Current?.Spawn(_ => workspace.Resolver.Server());
    }
  }

  private async Task<OperationResult> SetUpWith(
      Workspace workspace,
      McmodSetupRequest request,
      Ref gameSource,
      List<(string Argument, PackageRequest Request)> others,
      McmodOperationOptions options,
      List<string>? updated) {
    Candidate game = await FirstCandidate(
        workspace, PackageDisplay.Name(gameSource), new PackageRequest(gameSource, null));
    workspace.Solver.ChosenGame = new ChosenGame(
        game.Package.Version, VirtualGame.BuildHint(gameSource), workspace.Environment.Side);
    Candidate? loader = request.Loader ? await FindLoader(workspace, request) : null;
    List<PackageRequest> setupRequests = [new PackageRequest(gameSource, null)];
    if (loader is not null) {
      setupRequests.Add(
          new PackageRequest(GameSetup.LoaderSource(loader.Package.Version), null));
    }

    await _ui.PrintInfo($"Setting up the game {game.Package.Version}"
        + $" ({GameSetup.Name(request.Build)})"
        + (loader is null ? " without a loader." : $" with LeviLamina {loader.Package.Version}."));

    (_, Dictionary<string, Candidate> pinnedAs, List<string> othersUnpinned) = updated is null
        ? await InstallRequests(workspace, others)
        : ([], new(StringComparer.Ordinal), updated);
    List<PackageRequest> requests = [.. setupRequests, .. others.Select(o => o.Request)];

    // The game and the loader the workspace had are chosen again; every other explicitly
    // installed package is kept, but those that lip update requests again.
    List<string> previous = GameAndLoader(workspace);
    List<LockedPackage> kept = [
      .. workspace.Lock.Packages.Where(
          p => p.Explicit && !previous.Any(i => SameIdentity(i, p.Identity))
              && !(updated ?? []).Any(i => SameIdentity(i, p.Identity))),
    ];
    List<string> unpinned = [.. previous, .. othersUnpinned];

    SetPlan plan;
    List<LockedPackage> leftOut = [];
    try {
      plan = await MakePlan(
          workspace,
          requests,
          unpinned: unpinned,
          explicitIdentities: [.. kept.Select(p => p.Identity)],
          pinnedAs: pinnedAs,
          preferDependencyPackages: updated is not null);
      RequireNoLoader(plan, loader);
    }
    catch (DependencyResolutionException first) {
      RunTrace.Write("resolve", "With the kept packages as they are: " + first);
      // The kept packages may change version too, by their sources; a kept package that does not
      // work with the game and the loader alone is left out.
      List<(LockedPackage Package, PackageRequest Request)> keptRequests = [
        .. kept.Select(p => (p, new PackageRequest(ParseRecordedSource(p), null))),
      ];
      using IDisposable? ahead = ReadAhead(workspace, keptRequests.Select(k => k.Request));
      foreach ((LockedPackage package, PackageRequest keptRequest) in keptRequests) {
        try {
          RequireNoLoader(await MakePlan(
              workspace,
              [.. setupRequests, keptRequest],
              unpinned: unpinned,
              explicitIdentities: [],
              preferDependencyPackages: true), loader);
        }
        catch (Exception ex) when (ex is DependencyResolutionException
            or InvalidOperationException or LipException or ArchiveUnavailableException
            or McmodInstallException) {
          // Including a package whose source cannot be resolved any more, e.g. a local file
          // that was deleted.
          RunTrace.Write("resolve", $"Leaving out {package.Identity}: {ex}");
          leftOut.Add(package);
        }
      }

      try {
        plan = await MakePlan(
            workspace,
            [
              .. requests,
              .. keptRequests.Where(k => !leftOut.Contains(k.Package)).Select(k => k.Request),
            ],
            unpinned: unpinned,
            explicitIdentities: [],
            preferDependencyPackages: true);
        RequireNoLoader(plan, loader);
      }
      catch (DependencyResolutionException ex) {
        throw new DependencyResolutionException(
            ex.Message, ex.InnerException, ex.Reasons,
            [
              .. ex.Hints,
              "The packages you installed do not work together with this game and loader. Choose"
                  + " another game or loader, or uninstall some of the packages first.",
            ],
            roleBuildClash: ex.RoleBuildClash);
      }
    }

    ChangeSet changes = await Changes(workspace, options, plan);
    LeftOutPackages? leftOutPackages = leftOut.Count > 0
        ? await NameLeftOut(leftOut, game, loader, options)
        : null;

    if (changes.Changes.OfType<InstallChange>().Any(
        c => VirtualGame.Is(c.Candidate.Source))) {
      await AcceptLicense(options);
    }

    OperationResult result = await Execute(workspace, options, changes);
    return leftOutPackages is null ? result : result with { LeftOut = leftOutPackages };
  }

  /// The loader of a setup (protocol/lip-setup.1.scd, "The loader"): LeviLamina of the version
  /// asked for, or else of the loader for the game that the file of LeviLamina in the catalogue
  /// tells; its package, from the loader source, must fit the game.
  private async Task<Candidate> FindLoader(Workspace workspace, McmodSetupRequest request) {
    SemVersion game = request.Game
        ?? throw new ArgumentException("The setup has no game version.", nameof(request));
    SemVersion? version = request.LoaderVersion;
    if (version is null) {
      await _ui.PrintInfo($"Finding the newest LeviLamina for the game {game}...");
      LoaderSupport support = await ReadLoaderSupport();
      version = Loaders(support.VersionsFor(game)).FirstOrDefault();
      if (version is null) {
        BedrockServer server = await workspace.Resolver.Server();
        List<string> games = [
          .. server.ReleaseVersions.Where(support.Supports).Select(v => v.ToString()).Take(5),
        ];
        throw new LipException(
            ErrorCodes.LoaderNoCompatibleVersion,
            $"No version of LeviLamina supports the game {game}."
            + (games.Count == 0
                ? ""
                : $" Supported games include {string.Join(", ", games)}."));
      }
    }

    Ref source = GameSetup.LoaderSource(version);
    Candidate candidate = await FirstCandidate(
        workspace, PackageDisplay.Name(source), new PackageRequest(source, null));
    if (!GameSetup.Fits(candidate, game)) {
      throw new LipException(
          ErrorCodes.LoaderVersionUnsupported,
          $"LeviLamina {version} does not support the game {game}: it needs the game "
          + (GameSetup.GameRange(candidate)?.ToString() ?? "(none named)") + ". Set up the"
          + " game it needs"
          + (request.LoaderVersion is null
              ? ", or name another version of LeviLamina (--loader levilamina@<version>)."
              : ", or leave out the version of the loader (--loader levilamina) to get the"
                + $" newest LeviLamina for the game {game}."));
    }

    return candidate;
  }

  /// A setup without a loader holds no package of the loader source (protocol/lip-setup.1.scd,
  /// "Setting up").
  private static void RequireNoLoader(SetPlan plan, Candidate? loader) {
    if (loader is null && plan.Members.FirstOrDefault(
        c => GameSetup.IsLoaderRepository(c.Package.Id)) is { } needed) {
      throw new DependencyResolutionException(
          $"The packages need {PackageDisplay.NameAndVersion(needed)}, but the setup has no"
          + " loader.");
    }
  }

  /// The left out packages of a setup (protocol/lip-setup.1.scd, "Setting up"), which a dry run
  /// names. The SDK asks nothing about them (protocol/lip-sdk.3.scd, "Host
  /// interfaces"): lip names them and asks the user before it carries out the setup, from its
  /// dry run (OperationResult.LeftOut).
  private async Task<LeftOutPackages> NameLeftOut(
      List<LockedPackage> leftOut, Candidate game, Candidate? loader, McmodOperationOptions options) {
    LeftOutPackages packages = new(
        $"the game {game.Package.Version}"
            + (loader is null ? " without a loader" : $" with LeviLamina {loader.Package.Version}"),
        [.. leftOut.Select(p => $"{PackageDisplay.Name(p)} {p.Version}")],
        [.. leftOut.Select(PackageDisplay.Name)],
        [.. leftOut.Select(p => p.Identity)]);
    if (options.DryRun) {
      await _ui.PrintWarning(
          $"Dry run: these packages have no version for {packages.Setup}, so the setup would"
          + $" uninstall them: {string.Join(", ", packages.Packages)}");
    }

    return packages;
  }

  /// The license of the game (protocol/lip-setup.1.scd, "The license"): the host asks for it when
  /// the operation asks it to install the game (IConfirmer.ConfirmGameAsync); a dry run
  /// only says it would ask, unless the user accepted it with --accept-eula.
  private async Task AcceptLicense(McmodOperationOptions options) {
    if (options.DryRun && !options.AcceptEula) {
      await _ui.PrintInfo(GameSetup.EulaDryRunMessage
          + $" ({GameSetup.EulaUrl}) and the Privacy Policy ({GameSetup.PrivacyPolicyUrl}),"
          + " unless you give --accept-eula.");
    }
  }

  /// The identities of the game and the loader of a workspace, which only a setup changes.
  private static List<string> GameAndLoader(Workspace workspace) => [
    .. new[] { GameSetup.Game(workspace.Lock), GameSetup.Loader(workspace.Lock) }
        .OfType<LockedPackage>().Select(p => p.Identity),
  ];

  /// Fails when an install or update of the arguments other than a setup would install the
  /// loader in a workspace without one, or, in a workspace without a game, a mod or a package of
  /// the server or the loader (protocol/lip-install.1.scd, "The game and the loader",
  /// protocol/lip-update.1.scd).
  private static void CheckGameAndLoader(
      Workspace workspace, IReadOnlyList<string> arguments, SetPlan plan) {
    List<Candidate> installed = [
      .. plan.Members.Where(m => !workspace.Lock.Packages.Any(p => IsSamePackage(workspace.Lock, p, m))),
    ];
    if (GameSetup.Game(workspace.Lock) is not { } game) {
      // The loader or a mod that needs the server says more than the server does.
      foreach (Candidate member in installed.OrderBy(
          m => VirtualGame.Is(m.Package.Id))) {
        RequireGame(arguments, member);
      }

      return;
    }

    if (GameSetup.Loader(workspace.Lock) is null && installed.FirstOrDefault(
        m => GameSetup.IsLoaderRepository(m.Package.Id)) is { } loader) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          (arguments.Count == 0 ? "Updating" : $"Installing {string.Join(' ', arguments)}")
          + $" would install {PackageDisplay.NameAndVersion(loader)}, a loader, but the game"
          + $" {game.Version} of this workspace is set up without one.");
    }
  }

  /// Fails when lip install of the arguments in a workspace without a game would get a mod or a
  /// package of the server or the loader, the candidate, other than by a setup
  /// (protocol/lip-install.1.scd, "The game and the loader"). The message does not name the loader:
  /// lip sets up the game for a package that names what it needs, and the loader only when a
  /// package needs it.
  private static void RequireGame(IReadOnlyList<string> arguments, Candidate candidate) {
    bool nonCoreAsset = candidate.Package.Entry.Assets.Any(a => !a.IsBuiltIn);
    if (!nonCoreAsset && !VirtualGame.Is(candidate.Package.Id)
        && !GameSetup.IsLoaderRepository(candidate.Package.Id)) {
      return;
    }

    string named = string.Join(' ', arguments);
    string what = PackageDisplay.NameAndVersion(candidate) + (
        nonCoreAsset ? ", which needs a game"
        : GameSetup.IsLoaderRepository(candidate.Package.Id) ? ", the loader, which needs a game"
        : ", the game");
    throw new LipException(
        ErrorCodes.PkgGameVersionUnsupported,
        "This workspace has no game yet, and "
        + (arguments.Count == 0 ? "updating" : $"installing {named}") + $" would install {what}."
        + (arguments.Count == 0
            ? ""
            : " The game is set up automatically only for a package that depends on"
              + $" {VirtualGame.Id} or {GameSetup.LoaderRepository}, and"
              + (arguments.Count == 1 ? " it does" : " they do") + " not."));
  }

  /// A failure to satisfy the requests with the game and the loader as they are, with what to do
  /// about it (protocol/lip-install.1.scd, "The game and the loader").
  private static DependencyResolutionException WithGameHint(
      Workspace workspace, DependencyResolutionException ex, string command) {
    // The game of an instance is the launcher's, which lip setup does not set up.
    LockedPackage? game = GameSetup.Game(workspace.Lock);
    if (game is null || workspace.Environment.Side != McmodSide.Server) {
      return ex;
    }

    LockedPackage? loader = GameSetup.Loader(workspace.Lock);
    string hint = $"The game of this workspace is {game.Version}"
        + (loader is null ? ", without a loader" : $", with LeviLamina {loader.Version}")
        + $"; {command} does not change the game or loader.";
    return new DependencyResolutionException(
        ex.Message, ex.InnerException, ex.Reasons, [.. ex.Hints, hint],
        roleBuildClash: ex.RoleBuildClash);
  }

  private static Ref GameSource(GameBuild build, SemVersion? version) =>
      GameSetup.GameSource(build, version);

  private static async Task<Candidate?> FirstOrDefault(IAsyncEnumerable<Candidate> candidates) {
    await foreach (Candidate candidate in candidates) {
      return candidate;
    }

    return null;
  }
}
