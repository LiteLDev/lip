using Lip.Sdk.Catalog;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod.Install;
using Lip.Sdk.Mcmod.Lock;
using Lip.Sdk.Mcmod.Resolution;
using Semver;

namespace Lip.Sdk.Mcmod;

/// The build of a game (prot/lip-setup.1.scd, "Terms").
public enum GameBuild {
  Windows,
  Linux,
}

/// What lip setup sets up (prot/lip-setup.1.scd): the game version, the build, and the loader:
/// none when Loader is false; otherwise LeviLamina of LoaderVersion, or, when that is null, of the
/// loader for the game that the file of LeviLamina in the catalogue tells. Without a game
/// version, the game is chosen as prot/lip-setup.1.scd, "The game version" defines: the newest
/// game of the build without a loader, otherwise the newest game that the loader is for.
public sealed record SetupRequest(
    SemVersion? Game, GameBuild Build, bool Loader, SemVersion? LoaderVersion = null);

/// A version of the game that the builds list names, and whether it has a build for each build
/// of the game (prot/lip-tui.1.scd, "Server setup").
public sealed record GameVersion(SemVersion Version, bool Windows, bool Linux) {
  /// Whether the version has a build of the game of the build.
  public bool Has(GameBuild build) => build == GameBuild.Linux ? Linux : Windows;
}

/// A package argument of lip install that declares the game (prot/lip-install.1.scd, "Setting
/// up"), with the first candidate of its request: a pack, or, in a workspace without a game, a
/// package that depends on the server source or the loader source. ServerDep and LoaderDep are
/// its server dependency and its loader dependency, null when it has none; a pack has a server
/// dependency.
public sealed record GameDeclaration(
    string Argument,
    Candidate Candidate,
    PackageDependency? ServerDep,
    PackageDependency? LoaderDep,
    bool Pack);

/// The game and the loader of a workspace (prot/lip-setup.1.scd, "Terms").
public static class GameSetup {
  /// The loader source.
  public const string LoaderRepository = "github.com/LiteLDev/LeviLamina";

  /// The license of the game (prot/lip-setup.1.scd, "The license").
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
      Ref.TryParse(game.Source, out Ref? source, out _)
          && VirtualGame.BuildHint(source) == VirtualGame.LinuxBuild
          ? GameBuild.Linux
          : GameBuild.Windows;

  /// The name of a build, as --build takes it.
  public static string Name(GameBuild build) => build == GameBuild.Linux ? "linux" : "windows";

  public static bool IsLoaderRepository(string repository) =>
      PackageNames.AreEqual(repository, LoaderRepository);

  /// The source of the game request (prot/lip-setup.1.scd, "Setting up"):
  /// github.com/LiteLDev/minecraft, the Windows server, or github.com/LiteLDev/minecraft#linux;
  /// without a version, the same source without its ref.
  public static Ref GameSource(GameBuild build, SemVersion? version) => VirtualGame.SourceOf(
      build == GameBuild.Linux ? VirtualGame.LinuxBuild : "", version?.ToString());

  /// The source of the loader request; without a version, the loader source.
  public static Ref LoaderSource(SemVersion? version) =>
      Ref.Parse(LoaderRepository + (version is null ? "" : $"@{version}"), allowFile: false);

  /// Whether a package argument names the server (prot/lip-install.1.scd, "Setting up").
  public static bool NamesServer(Ref source) => VirtualGame.Is(source);

  /// Whether a package argument names the loader: the loader source without a variant, and
  /// without a ref or with a version (prot/lip-install.1.scd, "Setting up").
  public static bool NamesLoader(Ref source) =>
      source.Kind == RefKind.Spec && IsLoaderRepository(source.Target) && source.Variant == ""
      && source.GitRef is null or { Kind: GitRefKind.Version };

  /// The dependency on the server source of a modpack, which makes it a pack
  /// (prot/lip-install.1.scd, "Setting up"); null for a package that is no modpack. A modpack
  /// without one fails: it names no game.
  public static PackageDependency? PackDependency(Candidate candidate) {
    if (!candidate.Package.Entry.Modpack) {
      return null;
    }

    return ServerDependency(candidate) ?? throw new LipException(
        ErrorCodes.NotAModpack,
        $"{PackageDisplay.NameAndVersion(candidate)} is a modpack ('{VirtualDependency.Modpack}')"
        + $" but does not depend on {VirtualGame.Id}: a modpack names the game it is"
        + " for.");
  }

  /// The dependency of a package on the server source, or null when it has none
  /// (prot/lip-install.1.scd, "Setting up").
  public static PackageDependency? ServerDependency(Candidate candidate) =>
      candidate.Package.Entry.Dependencies
          .FirstOrDefault(d => d.Source.Kind == RefKind.Spec
              && VirtualGame.Is(d.Source.Target));

  /// The dependency of a package on the loader source without a variant, or null when it has none
  /// (prot/lip-install.1.scd, "Setting up").
  public static PackageDependency? LoaderDependency(Candidate candidate) =>
      candidate.Package.Entry.Dependencies
          .FirstOrDefault(d => d.Source.Kind == RefKind.Spec
              && IsLoaderRepository(d.Source.Target)
              && d.Source.Variant == "");

  /// Whether a dependency, by the key it has in deps, is one by which a package declares the
  /// game in a workspace without one (prot/lip-install.1.scd, "Setting up"): on the server
  /// source, whatever its variant, or on the loader source without a variant.
  public static bool DeclaresGame(string dependencyKey) {
    int hash = dependencyKey.IndexOf('#');
    string location = hash < 0 ? dependencyKey : dependencyKey[..hash];
    return VirtualGame.Is(location) || (hash < 0 && IsLoaderRepository(location));
  }

  /// How a package argument other than one that names the server or the loader, whose request
  /// has the candidate first, declares the game (prot/lip-install.1.scd, "Setting up"): as a
  /// pack; or, when the workspace has no game, by its dependency on the server source, on the
  /// loader source, or both. Null when it does not.
  public static GameDeclaration? Declaration(
      string argument, Candidate candidate, bool workspaceHasGame) {
    if (PackDependency(candidate) is { } serverDep) {
      return new GameDeclaration(
          argument, candidate, serverDep, LoaderDependency(candidate), Pack: true);
    }

    if (workspaceHasGame) {
      return null;
    }

    PackageDependency? server = ServerDependency(candidate);
    PackageDependency? loader = LoaderDependency(candidate);
    return server is null && loader is null
        ? null
        : new GameDeclaration(argument, candidate, server, loader, Pack: false);
  }

  /// Whether a pack with these dependencies needs a setup to be updated: the workspace has a
  /// game, and the game or the loader does not satisfy them (prot/lip-update.1.scd, "Updating a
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

  /// Whether a package of the loader fits a game version (prot/lip-setup.1.scd, "Terms").
  public static bool Fits(Candidate loader, SemVersion game) =>
      GameRange(loader) is { } range && VirtualGame.Satisfies(range, game);

  /// Whether an answer to a question of lip setup is yes.
  public static bool IsYes(string? answer) =>
      answer?.Trim().ToLowerInvariant() is "y" or "yes";
}

/// lip setup (prot/lip-setup.1.scd), and lip install carried out as it
/// (prot/lip-install.1.scd, "Setting up").
public partial class McmodService {
  /// lip setup (prot/lip-setup.1.scd).
  public async Task<OperationResult> Setup(SetupRequest request, OperationOptions options) {
    using WorkspaceMutex? mutex = await BeginOperation(options);
    Workspace workspace = await OpenWorkspace(options);
    return await SetUp(workspace, await WithGame(workspace, request), [], options);
  }

  /// The setup with its game version: that of the request, or else the one that
  /// prot/lip-setup.1.scd, "The game version" chooses.
  private async Task<SetupRequest> WithGame(Workspace workspace, SetupRequest request) {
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
            GameSetup.LoaderSource(version), "lip setup --game <version> --loader levilamina")
        : await NewestLoaderAndGame(workspace, request.Build);
    return request with { Game = gameVersion, LoaderVersion = loaderVersion };
  }

  /// The versions of LeviLamina for the games, as the file of LeviLamina in the catalogue tells
  /// (prot/lip-catalog.7.scd, "Compatibility of the server"). Fails when the file cannot be
  /// read: lip then cannot choose a version of LeviLamina, which the user may name instead.
  private async Task<LoaderSupport> ReadLoaderSupport() {
    try {
      return await _readLoaderSupport(CancellationToken.None);
    }
    catch (CatalogUnavailableException ex) {
      throw new LipException(
          ErrorCodes.FetchLoaderDb,
          "lip chooses the version of LeviLamina from the file of LeviLamina in the catalogue"
          + $" ({ModCatalogClient.DetailUrl(GameSetup.LoaderRepository)}), which cannot be read:"
          + $" {ex.Message} Try again later, or name the version of LeviLamina, e.g. 'lip setup"
          + " --game <version> --loader levilamina@<version>'.",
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
  /// (prot/lip-setup.1.scd, "The game version"): the first pair found by searching the versions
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
        $"No version of LeviLamina that the catalogue lists is for a game of the server"
        + $" {VirtualGame.Id}" + (build == GameBuild.Linux ? " for Linux" : "")
        + ". Name the game and the version of LeviLamina, e.g. 'lip setup --game <version>"
        + " --loader levilamina@<version>'.");
  }

  /// The game for a loader without a game version: the newest game that the first candidate of
  /// the loader source fits, with the version of that candidate (prot/lip-setup.1.scd, "The
  /// game version", prot/lip-install.1.scd, "Setting up"). instead names what the user may run
  /// instead when the loader names no game.
  private async Task<(SemVersion Game, SemVersion Loader)> GameForLoader(
      Workspace workspace, GameBuild build, string argument, Ref loaderSource, string instead) {
    Candidate candidate = await FirstCandidate(
        workspace, argument, new PackageRequest(loaderSource, null));
    VersionRange range = GameSetup.GameRange(candidate)
        ?? throw new LipException(
            ErrorCodes.PkgGameVersionUnsupported,
            $"{PackageDisplay.NameAndVersion(candidate)} does not name the game it needs (it has"
            + $" no dependency on {VirtualGame.Id}), so lip cannot tell which game to"
            + $" set up for it. Name the game too, e.g. '{instead}'.");
    Candidate? gameCandidate = await FirstOrDefault(workspace.Resolver.ResolveLazy(
        GameSource(build, null), range, workspace.Environment));
    if (gameCandidate is null) {
      throw new LipException(
          ErrorCodes.PkgGameVersionUnsupported,
          $"{PackageDisplay.NameAndVersion(candidate)} needs the game {range}, which the"
          + $" server {VirtualGame.Id} does not have"
          + (build == GameBuild.Linux ? " for Linux" : "") + " (yet). Name an older LeviLamina,"
          + " e.g. 'lip setup --loader levilamina@<version>', or set up another game with 'lip"
          + " setup --game <version> --loader levilamina'.");
    }

    return (gameCandidate.Package.Version, candidate.Package.Version);
  }

  /// LeviLamina has no Linux build (prot/lip-setup.1.scd, "Setting up").
  private static LipException LinuxLoader() => new(
      ErrorCodes.LoaderNoCompatibleVersion,
      "LeviLamina has no Linux build, so the Linux server cannot have it. Set up the Windows"
      + " server (--build windows, which lip runs through Wine off Windows), or the Linux"
      + " server without a loader (leave out --loader).");

  /// The versions of the game that the builds list names, as the interface offers them for a new
  /// server (prot/lip-tui.1.scd, "Server setup"): the versions that are not of one build only,
  /// from highest to lowest, then the others, from highest to lowest. Throws
  /// ArchiveUnavailableException when the builds list cannot be obtained.
  public async Task<IReadOnlyList<GameVersion>> GameVersions() {
    BedrockServer server = await CreateResolver().Server();
    return [
      .. server.ReleaseVersions.Concat(server.Versions.Where(v => v.IsPrerelease))
          .Select(v => new GameVersion(
              v, server.HasBuild(GameBuild.Windows, v), server.HasBuild(GameBuild.Linux, v))),
    ];
  }

  /// The versions of LeviLamina that fit a game version (prot/lip-tui.1.scd, "Server setup"):
  /// the versions of LeviLamina for it that the file of LeviLamina in the catalogue tells,
  /// those that are not prereleases first, each in the order of the file, the newest first.
  /// Throws CatalogUnavailableException when that file cannot be read.
  public async Task<IReadOnlyList<SemVersion>> LoaderVersions(
      SemVersion game, CancellationToken cancellationToken = default) {
    LoaderSupport support = await _readLoaderSupport(cancellationToken);
    return [.. Loaders(support.VersionsFor(game))];
  }

  /// The setup that lip install with arguments naming the server, naming the loader, or
  /// declaring the game is carried out as (prot/lip-install.1.scd, "Setting up").
  private async Task<SetupRequest> SetupFromArguments(
      Workspace workspace,
      List<(string Argument, PackageRequest Request)> requests,
      List<GameDeclaration> declarations) {
    List<(string Argument, Ref Source)> servers = [
      .. requests.Where(r => GameSetup.NamesServer(r.Request.Ref))
          .Select(r => (r.Argument, r.Request.Ref)),
    ];
    List<(string Argument, Ref Source)> loaders = [
      .. requests.Where(r => GameSetup.NamesLoader(r.Request.Ref))
          .Select(r => (r.Argument, r.Request.Ref)),
    ];
    List<string> serverSpecifiers = [
      .. servers.Select(s => s.Argument),
      .. declarations.Where(d => d.Pack).Select(d => d.Argument),
    ];
    List<string> loaderSpecifiers = [
      .. loaders.Select(l => l.Argument),
      .. declarations.Where(d => d.Pack && d.LoaderDep is not null).Select(d => d.Argument),
    ];
    if (serverSpecifiers.Count > 1 || loaderSpecifiers.Count > 1) {
      bool isServer = serverSpecifiers.Count > 1;
      List<string> twice = isServer ? serverSpecifiers : loaderSpecifiers;
      throw new LipException(
          ErrorCodes.PkgAlreadyInstalled,
          $"The arguments '{twice[0]}' and '{twice[1]}' both name the"
          + (isServer ? " game" : " loader") + " of the server, which a workspace has"
          + " once. Name it once.");
    }

    (string Argument, Ref Source)? server = servers.Count == 1 ? servers[0] : null;
    (string Argument, Ref Source)? loader = loaders.Count == 1 ? loaders[0] : null;
    GameBuild build = GameBuild.Windows;
    SemVersion? game = null;
    if (server is (string serverArgument, Ref serverSource)) {
      if (serverSource.Variant is not ("" or "windows" or VirtualGame.LinuxBuild)) {
        throw new LipException(
            ErrorCodes.PkgInvalidArgument,
            $"'{serverArgument}' names the variant '{serverSource.Variant}' of the server, which"
            + $" has none: its variants are {VirtualGame.Id} (the Windows server, also"
            + $" #windows) and {VirtualGame.Id}#{VirtualGame.LinuxBuild}.");
      }

      build = serverSource.Variant == VirtualGame.LinuxBuild
          ? GameBuild.Linux
          : GameBuild.Windows;
      if (serverSource.GitRef is { } gitRef) {
        if (gitRef.Kind != GitRefKind.Version) {
          throw new LipException(
              ErrorCodes.PkgInvalidArgument,
              $"'{serverArgument}': lip installs the server by version only, e.g."
              + $" '{VirtualGame.Id}@1.21.0', not by branch, tag or commit.");
        }

        game = SemVersion.Parse(gitRef.Name, SemVersionStyles.Strict);
      }
    }

    if (declarations.Count > 0) {
      return await SetupFromDeclarations(
          workspace, declarations,
          server is { } s ? (s.Argument, build, game) : null,
          loader);
    }

    if (loader is not (string loaderArgument, Ref loaderSource)) {
      game ??= (await FirstCandidate(
          workspace, server!.Value.Argument,
          new PackageRequest(GameSource(build, null), null))).Package.Version;
      return new SetupRequest(game, build, Loader: false);
    }

    SemVersion? loaderVersion = loaderSource.GitRef is { } loaderRef
        ? SemVersion.Parse(loaderRef.Name, SemVersionStyles.Strict)
        : null;
    if (game is not null) {
      // The game is given: without a version, the loader is the loader for it that the
      // catalogue tells.
      return new SetupRequest(game, build, Loader: true, loaderVersion);
    }

    if (build == GameBuild.Linux) {
      throw LinuxLoader();
    }

    // The game is the one that lip setup chooses without --game for the loader.
    (SemVersion loaderGame, SemVersion loaderOf) = loaderVersion is null
        ? await NewestLoaderAndGame(workspace, build)
        : await GameForLoader(
            workspace, build, loaderArgument, loaderSource,
            $"lip install {loaderArgument} {VirtualGame.Id}@<version>");
    return new SetupRequest(loaderGame, build, Loader: true, loaderOf);
  }

  /// The setup derived from the arguments that declare the game, with the argument that names
  /// the server (its build, and its game version when it has one) and the one that names the
  /// loader, if any (prot/lip-install.1.scd, "Setting up"): every server dependency and the
  /// argument that names the server select the build, which must be the same; without a loader
  /// dependency and an argument that names the loader, the newest game that satisfies them all
  /// and no loader; otherwise the first loader that satisfies them, searched from the first,
  /// with the newest such game that it fits. So the loader is set up only when something
  /// depends on it, and a package that depends on the loader alone gets the game it needs.
  private async Task<SetupRequest> SetupFromDeclarations(
      Workspace workspace,
      List<GameDeclaration> declarations,
      (string Argument, GameBuild Build, SemVersion? Game)? serverArg,
      (string Argument, Ref Source)? loaderArg) {
    List<(string Who, GameBuild Build)> builds = [];
    if (serverArg is { } named) {
      builds.Add(($"'{named.Argument}'", named.Build));
    }

    foreach (GameDeclaration declaration in declarations) {
      if (declaration.ServerDep is not { } serverDep) {
        continue;
      }

      string variant = serverDep.Source.Variant;
      if (variant is not ("" or "windows" or VirtualGame.LinuxBuild)) {
        throw new LipException(
            ErrorCodes.PkgInvalidPackage,
            $"{PackageDisplay.NameAndVersion(declaration.Candidate)} depends on variant"
            + $" '{variant}' of the server, which has none: its variants are"
            + $" {VirtualGame.Id} (the Windows server, also #windows) and"
            + $" {VirtualGame.Id}#{VirtualGame.LinuxBuild}.");
      }

      builds.Add((
          PackageDisplay.NameAndVersion(declaration.Candidate),
          variant == VirtualGame.LinuxBuild ? GameBuild.Linux : GameBuild.Windows));
    }

    GameBuild build = builds.Count == 0 ? GameBuild.Windows : builds[0].Build;
    if (builds.FirstOrDefault(b => b.Build != build) is { Who: not null } other) {
      throw new LipException(
          ErrorCodes.PkgGameVersionUnsupported,
          $"{builds[0].Who} needs the {GameSetup.Name(build)} server and {other.Who} the"
          + $" {GameSetup.Name(other.Build)} server, but a workspace has one game, so they"
          + " cannot be installed together.");
    }

    // What each argument needs of the game and of the loader, for the messages.
    SemVersion? namedGame = serverArg?.Game;
    List<string> needs = [
      .. namedGame is null
          ? (string[])[]
          : [$"'{serverArg!.Value.Argument}' names the game {namedGame}"],
      .. declarations.Where(d => d.ServerDep is not null).Select(
          d => $"{PackageDisplay.NameAndVersion(d.Candidate)} needs the game {d.ServerDep!.Range}"),
    ];
    IVersionConstraint? gameRange = AllVersionConstraints.Of([
      .. namedGame is null ? (IVersionConstraint[])[] : [new ExactVersionConstraint(namedGame)],
      .. declarations.Select(d => d.ServerDep?.Range).OfType<VersionRange>(),
    ]);
    Ref gameSource = GameSource(build, null);
    string noGame = $"No game of the server {VirtualGame.Id}"
        + (build == GameBuild.Linux ? " for Linux" : "")
        + (needs.Count == 0 ? " is available."
            : " satisfies " + (needs.Count == 1 ? "it: " : "them all: ")
                + string.Join("; ", needs) + ".");

    if (loaderArg is null && declarations.All(d => d.LoaderDep is null)) {
      Candidate? gameCandidate = await FirstOrDefault(workspace.Resolver.ResolveLazy(
          gameSource, gameRange, workspace.Environment));
      return gameCandidate is null
          ? throw new LipException(ErrorCodes.PkgGameVersionUnsupported, noGame)
          : new SetupRequest(gameCandidate.Package.Version, build, Loader: false);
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

    Ref loaderSource = loaderArg?.Source ?? GameSetup.LoaderSource(null);
    IVersionConstraint? loaderRange = AllVersionConstraints.Of(
        declarations.Select(d => d.LoaderDep?.Range).OfType<VersionRange>());
    await foreach (Candidate loaderCandidate in workspace.Resolver.ResolveLazy(
        loaderSource, loaderRange, workspace.Environment)) {
      VersionRange? loaderGameRange = GameSetup.GameRange(loaderCandidate);
      if (loaderGameRange is null) {
        continue;
      }

      Candidate? matchedGame = matchingGames.FirstOrDefault(
          g => VirtualGame.Satisfies(loaderGameRange, g.Package.Version));
      if (matchedGame is not null) {
        return new SetupRequest(
            matchedGame.Package.Version, build, Loader: true, loaderCandidate.Package.Version);
      }
    }

    needs.AddRange([
      .. loaderArg is { } l ? [$"'{l.Argument}' names the loader"] : (string[])[],
      .. declarations.Where(d => d.LoaderDep is not null).Select(
          d => $"{PackageDisplay.NameAndVersion(d.Candidate)} needs"
              + $" {GameSetup.LoaderRepository} {d.LoaderDep!.Range}"),
    ]);
    throw new LipException(
        ErrorCodes.LoaderNoCompatibleVersion,
        $"No combination of the game {VirtualGame.Id} and the loader"
        + $" {GameSetup.LoaderRepository} satisfies "
        + (needs.Count == 1 ? "it: " : "them all: ") + string.Join("; ", needs) + ".");
  }

  /// Carries out a setup (prot/lip-setup.1.scd, "Setting up") with the requests of the other
  /// package arguments of lip install, if any. For lip update (prot/lip-update.1.scd, "Updating
  /// a pack"), updated holds the identities of the packages that others request again: they may
  /// be installed already, are chosen again, and are not kept packages.
  private async Task<OperationResult> SetUp(
      Workspace workspace,
      SetupRequest request,
      List<(string Argument, PackageRequest Request)> others,
      OperationOptions options,
      List<string>? updated = null) {
    if (request.Build == GameBuild.Linux && request.Loader) {
      throw LinuxLoader();
    }

    Ref gameSource = GameSource(
        request.Build,
        request.Game
            ?? throw new ArgumentException("The setup has no game version.", nameof(request)));
    Candidate game = await FirstCandidate(
        workspace, PackageDisplay.Name(gameSource), new PackageRequest(gameSource, null));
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
            ]);
      }
    }

    ChangeSet changes = await Changes(workspace, options, plan);
    if (leftOut.Count > 0) {
      await ConfirmLeftOut(leftOut, game, loader, options);
    }

    if (changes.Changes.OfType<InstallChange>().Any(
        c => VirtualGame.Is(c.Candidate.Source))) {
      await AcceptLicense(options);
    }

    return await Execute(
        workspace, options, changes, prepareSystem: request.Build == GameBuild.Windows);
  }

  /// The loader of a setup (prot/lip-setup.1.scd, "The loader"): LeviLamina of the version
  /// asked for, or else of the loader for the game that the file of LeviLamina in the catalogue
  /// tells; its package, from the loader source, must fit the game.
  private async Task<Candidate> FindLoader(Workspace workspace, SetupRequest request) {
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
                : $" LeviLamina supports the games {string.Join(", ", games)} among others; set"
                  + $" up one of them, e.g. 'lip setup --game {games[0]}'.")
            + " To run the game without a loader, leave out --loader.");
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

  /// A setup without a loader holds no package of the loader source (prot/lip-setup.1.scd,
  /// "Setting up").
  private static void RequireNoLoader(SetPlan plan, Candidate? loader) {
    if (loader is null && plan.Members.FirstOrDefault(
        c => GameSetup.IsLoaderRepository(c.Package.Id)) is { } needed) {
      throw new DependencyResolutionException(
          $"The packages need {PackageDisplay.NameAndVersion(needed)}, but the setup has no"
          + " loader.");
    }
  }

  /// Names the left out packages, and asks the user whether to uninstall them, unless the user
  /// confirmed the plan already (prot/lip-setup.1.scd, "Setting up").
  private async Task ConfirmLeftOut(
      List<LockedPackage> leftOut, Candidate game, Candidate? loader, OperationOptions options) {
    string setup = $"the game {game.Package.Version}"
        + (loader is null ? " without a loader" : $" with LeviLamina {loader.Package.Version}");
    string names = string.Join(", ", leftOut.Select(p => $"{PackageDisplay.Name(p)} {p.Version}"));
    if (options.DryRun) {
      await _ui.PrintWarning(
          $"Dry run: these packages have no version for {setup}, so the setup would uninstall"
          + $" them, after asking you to confirm it: {names}");
      return;
    }

    await _ui.PrintWarning(
        $"These packages have no version for {setup}, so the setup uninstalls them: {names}");
    if (options.Confirmed) {
      return;
    }

    string answer;
    try {
      answer = await _ui.Ask("yes to uninstall them, or anything else to stop");
    }
    catch (CannotAskException ex) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"lip setup would uninstall {names}, which have no version for {setup}, but cannot ask"
          + " you to confirm it here. Uninstall them first with 'lip uninstall "
          + string.Join(' ', leftOut.Select(PackageDisplay.Name)) + "', then set up again.",
          ex);
    }

    if (!GameSetup.IsYes(answer)) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          "You did not confirm uninstalling the packages, so lip did not change the workspace.");
    }
  }

  /// Asks the user to accept the license of the game, unless they accepted it with --accept-eula
  /// (prot/lip-setup.1.scd, "The license"). A dry run only says it would ask.
  private async Task AcceptLicense(OperationOptions options) {
    if (options.AcceptEula) {
      return;
    }

    if (options.DryRun) {
      await _ui.PrintInfo(GameSetup.EulaDryRunMessage
          + $" ({GameSetup.EulaUrl}) and the Privacy Policy ({GameSetup.PrivacyPolicyUrl}),"
          + " unless you give --accept-eula.");
      return;
    }

    await _ui.PrintInfo(
        "The Minecraft server is available under the Minecraft End User License Agreement"
        + $" ({GameSetup.EulaUrl}) and the Microsoft Privacy Policy"
        + $" ({GameSetup.PrivacyPolicyUrl}). Read them before you go on.");
    string answer;
    try {
      answer = await _ui.Ask("yes to accept the Minecraft EULA and the Privacy Policy");
    }
    catch (CannotAskException ex) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          "Installing the Minecraft server needs you to accept the Minecraft EULA and the"
          + " Privacy Policy named above, but lip cannot ask you here. If you accept them, run"
          + " the command again with --accept-eula.",
          ex);
    }

    if (!GameSetup.IsYes(answer)) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          "You did not accept the Minecraft EULA, so lip did not change the workspace.");
    }
  }

  /// The identities of the game and the loader of a workspace, which only a setup changes.
  private static List<string> GameAndLoader(Workspace workspace) => [
    .. new[] { GameSetup.Game(workspace.Lock), GameSetup.Loader(workspace.Lock) }
        .OfType<LockedPackage>().Select(p => p.Identity),
  ];

  /// Fails when an install or update of the arguments other than a setup would install the
  /// loader in a workspace without one, or, in a workspace without a game, a mod or a package of
  /// the server or the loader (prot/lip-install.1.scd, "The game and the loader",
  /// prot/lip-update.1.scd).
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
          + $" {game.Version} of this workspace is set up without one, which only lip setup"
          + $" changes. Set it up with 'lip setup --game {game.Version} --loader levilamina',"
          + " then try again.");
    }
  }

  /// Fails when lip install of the arguments in a workspace without a game would get a mod or a
  /// package of the server or the loader, the candidate, other than by a setup
  /// (prot/lip-install.1.scd, "The game and the loader"). The message does not name the loader:
  /// lip sets up the game for a package that names what it needs, and the loader only when a
  /// package needs it.
  private static void RequireGame(IReadOnlyList<string> arguments, Candidate candidate) {
    bool mod = candidate.Package.Entry.McmodAsset is not null;
    if (!mod && !VirtualGame.Is(candidate.Package.Id)
        && !GameSetup.IsLoaderRepository(candidate.Package.Id)) {
      return;
    }

    string named = string.Join(' ', arguments);
    string what = PackageDisplay.NameAndVersion(candidate) + (
        mod ? ", a mod, which needs a game"
        : GameSetup.IsLoaderRepository(candidate.Package.Id) ? ", the loader, which needs a game"
        : ", the game");
    throw new LipException(
        ErrorCodes.PkgGameVersionUnsupported,
        "This workspace has no game yet, and "
        + (arguments.Count == 0 ? "updating" : $"installing {named}") + $" would install {what}."
        + (arguments.Count == 0
            ? ""
            : " lip sets up the game by itself only for a package that depends on"
              + $" {VirtualGame.Id} or {GameSetup.LoaderRepository}, and"
              + (arguments.Count == 1 ? " it does" : " they do") + " not.")
        + " Set up the server first with 'lip setup --game <version>' (see 'lip setup --help'),"
        + " then try again.");
  }

  /// A failure to satisfy the requests with the game and the loader as they are, with what to do
  /// about it (prot/lip-install.1.scd, "The game and the loader").
  private static DependencyResolutionException WithGameHint(
      Workspace workspace, DependencyResolutionException ex, string command) {
    LockedPackage? game = GameSetup.Game(workspace.Lock);
    if (game is null) {
      return ex;
    }

    LockedPackage? loader = GameSetup.Loader(workspace.Lock);
    string hint = $"The game of this workspace is {game.Version}"
        + (loader is null ? ", without a loader" : $", with LeviLamina {loader.Version}")
        + $"; {command} does not change them. To change them, run 'lip setup --game <version>'"
        + (loader is null ? "" : " --loader levilamina") + ".";
    return new DependencyResolutionException(
        ex.Message, ex.InnerException, ex.Reasons, [.. ex.Hints, hint]);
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
