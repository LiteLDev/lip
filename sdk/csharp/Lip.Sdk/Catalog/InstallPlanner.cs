namespace Lip.Sdk.Catalog;

/// The state of a package in the workspace of an instance: whether it is installed, explicitly,
/// at which version, and why it could not be queried ("" when it could).
public sealed record InstallState(
    bool Installed = false,
    bool Explicit = false,
    string InstalledVersion = "",
    string Error = "");

/// What deciding an install needs (InstallPlanner.Decide). Version is the version asked for,
/// "" for the newest that the game of the instance supports, else the newest; GameVersion the
/// build of the game of the instance ("1.21.50.07"); Db the loader list, null when it cannot be
/// read; Loader and Package the states of LeviLamina and of the package; LoaderVersion the
/// version of LeviLamina asked for, "" for the default.
public sealed record InstallPlanInput(
    CatalogVariant Variant,
    string Version = "",
    string GameVersion = "",
    LoaderDb? Db = null,
    InstallState? Loader = null,
    InstallState? Package = null,
    string LoaderVersion = "");

/// The decision for one install (InstallPlanner.Decide). Blocker is the code of what keeps the
/// install from running (InstallPlanner.Block*), null when nothing does.
public sealed record InstallPlan {
  public string Version { get; init; } = "";

  public CatalogFile? File { get; init; }

  /// Whether the version depends on LeviLamina.
  public bool RequiresLoader { get; init; }

  /// Whether the game of the instance satisfies the dependencies of the version on the game,
  /// and has a version of LeviLamina the version accepts (or it needs none).
  public bool GameCompatible { get; init; }

  /// The builds of the game the version supports: the catalogue's games, or for a version that
  /// depends on LeviLamina those of the loader list that also satisfy its game ranges.
  public IReadOnlyList<string> SupportedGames { get; init; } = [];

  /// Whether the installed LeviLamina satisfies the version.
  public bool LoaderCompatible { get; init; }

  /// Whether LeviLamina must be installed or changed first, to LoaderVersion; ReplacesLoader
  /// when one is installed already.
  public bool NeedsLoader { get; init; }

  public bool ReplacesLoader { get; init; }

  public bool LoaderDowngrade { get; init; }

  public IReadOnlyList<string> LoaderOptions { get; init; } = [];

  public string LoaderVersion { get; init; } = "";

  public string InstalledLoader { get; init; } = "";

  /// One of InstallPlanner.Action*.
  public string Action { get; init; } = "";

  public string InstalledVersion { get; init; } = "";

  public string? Blocker { get; init; }
}

/// The game and the LeviLamina of a new instance on which a version runs
/// (InstallPlanner.SetupTarget): Loader is null when no LeviLamina is set up.
public sealed record SetupTarget(string Game, string? Loader);

/// Installing from the catalogue (prot/lip-catalog.7.scd, "Installing from the catalogue" and
/// "Setting up an instance"): what a launcher installs for a variant of a mod, with which
/// LeviLamina, and the game and LeviLamina of a new instance for a modpack. The SDK installs no
/// game: the host sets up what SetupTarget names.
public static class InstallPlanner {
  public const string ActionInstall = "install";

  public const string ActionUpgrade = "upgrade";

  public const string ActionDowngrade = "downgrade";

  public const string ActionReinstall = "reinstall";

  /// Installs a package that is present only as a dependency at the same version, marking it
  /// as explicitly installed.
  public const string ActionPromote = "promote";

  /// The loader list cannot be read.
  public const string BlockLoaderDbUnavailable = "ERR_FETCH_LL_DB";

  public const string BlockGameUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED";

  public const string BlockLoaderCheckFailed = "ERR_PKG_QUERY_FAILED";

  public const string BlockNoCompatibleLoader = "ERR_LL_NO_COMPATIBLE_VERSION";

  public const string BlockLoaderVersionInvalid = "ERR_LL_VERSION_UNSUPPORTED";

  public const string BlockVersionNotFound = "ERR_PKG_VERSION_NOT_FOUND";

  /// What installing a version of a variant means for an instance.
  public static InstallPlan Decide(InstallPlanInput input) {
    ArgumentNullException.ThrowIfNull(input);
    string game = VersionOrder.NormalizeSemverInput(input.GameVersion);
    LoaderDb db = input.Db ?? new LoaderDb();
    InstallState loader = input.Loader ?? new InstallState();
    InstallState package = input.Package ?? new InstallState();
    IReadOnlyList<CatalogFile> files = input.Variant.Files;
    string want = input.Version.Trim();
    CatalogFile? file;
    if (want.Length > 0) {
      file = files.FirstOrDefault(f => string.Equals(
          VersionOrder.NormalizeSemverInput(f.Version), VersionOrder.NormalizeSemverInput(want),
          StringComparison.OrdinalIgnoreCase));
      if (file is null) {
        return new InstallPlan { Version = want, Blocker = BlockVersionNotFound };
      }
    } else {
      // The newest stable version that runs on the game, else the newest that runs on it,
      // else the newest.
      file = files.FirstOrDefault(f => VersionOrder.IsStable(f.Version)
              && SupportsGame(f, game, db))
          ?? files.FirstOrDefault(f => SupportsGame(f, game, db))
          ?? files.FirstOrDefault();
      if (file is null) {
        return new InstallPlan { Blocker = BlockVersionNotFound };
      }
    }

    bool requiresLoader = file.LoaderRanges.Count > 0;
    bool gameCompatible = SupportsGame(file, game, db);
    IReadOnlyList<string> supported = file.Games.Count > 0
        ? [.. file.Games]
        : requiresLoader && !db.IsEmpty
            ? [.. SupportedGameVersions(file.LoaderRanges, db)
                .Where(g => file.GameRanges.Count == 0 || GameVersions.SatisfiesAny(g, file.GameRanges))]
            : [];
    string installedLoader = loader.InstalledVersion.Trim();
    bool loaderCompatible = loader.Installed && installedLoader.Length > 0
        && VersionOrder.Compatible(installedLoader, file.LoaderRanges);
    bool checkFailed = requiresLoader && !loader.Installed && loader.Error.Trim().Length > 0;
    bool needsLoader = requiresLoader && !checkFailed && !loaderCompatible;
    bool replacesLoader = needsLoader && loader.Installed;
    List<string> options = requiresLoader && game.Length > 0 && !db.IsEmpty
        ? [.. db.Versions(game).Where(v => VersionOrder.Compatible(v, file.LoaderRanges))]
        : [];
    string loaderVersion = "";
    bool downgrade = false;
    if (needsLoader) {
      string wantLoader = input.LoaderVersion.Trim();
      loaderVersion = wantLoader.Length > 0
          ? options.LastOrDefault(v => string.Equals(
              VersionOrder.NormalizeSemverInput(v), VersionOrder.NormalizeSemverInput(wantLoader),
              StringComparison.OrdinalIgnoreCase)) ?? ""
          : options.FirstOrDefault(VersionOrder.IsStable) ?? options.FirstOrDefault() ?? "";
      downgrade = replacesLoader && installedLoader.Length > 0 && loaderVersion.Length > 0
          && ComparePlanVersions(loaderVersion, installedLoader) < 0;
    }

    string installedVersion = package.InstalledVersion.Trim();
    string action;
    if (!package.Installed) {
      action = ActionInstall;
    } else if (installedVersion.Length == 0) {
      action = ActionReinstall;
    } else {
      int d = ComparePlanVersions(file.Version, installedVersion);
      action = d > 0 ? ActionUpgrade
          : d < 0 ? ActionDowngrade
          : !package.Explicit ? ActionPromote
          : ActionReinstall;
    }

    string? blocker =
        requiresLoader && db.IsEmpty ? BlockLoaderDbUnavailable
        : (requiresLoader || file.GameRanges.Count > 0 || file.Games.Count > 0) && !gameCompatible
            ? BlockGameUnsupported
        : checkFailed ? BlockLoaderCheckFailed
        : needsLoader && options.Count == 0 ? BlockNoCompatibleLoader
        : needsLoader && loaderVersion.Length == 0 ? BlockLoaderVersionInvalid
        : null;
    return new InstallPlan {
      Version = file.Version,
      File = file,
      RequiresLoader = requiresLoader,
      GameCompatible = gameCompatible,
      SupportedGames = supported,
      LoaderCompatible = loaderCompatible,
      NeedsLoader = needsLoader,
      ReplacesLoader = replacesLoader,
      LoaderDowngrade = downgrade,
      LoaderOptions = options,
      LoaderVersion = loaderVersion,
      InstalledLoader = installedLoader,
      Action = action,
      InstalledVersion = installedVersion,
      Blocker = blocker,
    };
  }

  /// The version an update of a variant installs on an instance of the build game: the version
  /// Decide picks (the newest stable version the game supports), or null when no version runs
  /// on it. Without the game or the loader list, the newest stable version, else the newest.
  public static string? UpdateTarget(CatalogVariant variant, string game, LoaderDb? db) {
    ArgumentNullException.ThrowIfNull(variant);
    if (game.Trim().Length == 0 || db is null || db.IsEmpty || variant.Files.Count == 0) {
      return variant.Versions.FirstOrDefault(VersionOrder.IsStable)
          ?? variant.Versions.FirstOrDefault();
    }

    InstallPlan plan = Decide(new InstallPlanInput(variant, GameVersion: game, Db: db));
    return plan.Blocker is null && plan.GameCompatible ? plan.Version : null;
  }

  /// The game and the LeviLamina of a new instance on which a version with the LeviLamina
  /// ranges ranges and the game ranges gameRanges runs (prot/lip-catalog.7.scd, "Setting up an
  /// instance"). With LeviLamina ranges: the first pair found by searching the versions of
  /// LeviLamina of db that satisfy them, stable ones first and then newest first, and taking
  /// for each the newest game db has it for that satisfies every game range and that available
  /// accepts (null accepts every one). With game ranges only: the newest of games that
  /// satisfies every one of them, and no LeviLamina. Null when there is none.
  public static SetupTarget? SetupTargetOf(
      IReadOnlyCollection<string> ranges,
      IReadOnlyCollection<string> gameRanges,
      LoaderDb? db,
      IEnumerable<string> games,
      Func<string, bool>? available = null) {
    ArgumentNullException.ThrowIfNull(ranges);
    ArgumentNullException.ThrowIfNull(gameRanges);
    if (ranges.Count == 0) {
      return GameSetupTarget(gameRanges, games) is { } only ? new SetupTarget(only, null) : null;
    }

    if (db is null || db.IsEmpty) {
      return null;
    }

    List<string> candidates = [
      .. db.GameVersions().Where(g => GameVersions.SatisfiesAll(g, gameRanges)),
    ];
    foreach (string loader in SetupLoaders(ranges, db)) {
      foreach (string game in candidates) {
        if ((available is null || available(game)) && db.Versions(game).Contains(loader)) {
          return new SetupTarget(game, loader);
        }
      }
    }

    return null;
  }

  /// The game of a new instance for a version that depends on the game with the ranges
  /// gameRanges and on no LeviLamina: the newest of games (those a launcher can set up,
  /// GameVersionLists.SetupGames) that satisfies every one of them. Null when there are no
  /// ranges or no such game.
  public static string? GameSetupTarget(
      IReadOnlyCollection<string> gameRanges, IEnumerable<string> games) {
    if (gameRanges.Count == 0) {
      return null;
    }

    return games.Select(VersionOrder.NormalizeSemverInput).Where(g => g.Length > 0)
        .OrderByDescending(g => g, Comparer<string>.Create(VersionOrder.CompareVersions))
        .FirstOrDefault(g => GameVersions.SatisfiesAll(g, gameRanges));
  }

  /// The builds of the game of db, the newest first, that have a version of LeviLamina in one
  /// of ranges.
  public static IReadOnlyList<string> SupportedGameVersions(
      IReadOnlyCollection<string> ranges, LoaderDb db) =>
      ranges.Count == 0
          ? []
          : [
            .. db.GameVersions().Where(g => g.Trim().Length > 0
                && VersionOrder.CompatibleWithAny(ranges, db.Versions(g))).Select(g => g.Trim()),
          ];

  /// Whether a version runs on the build game: the catalogue's games decide when it gives them
  /// (with a version of LeviLamina for the game when the version needs one and the list is at
  /// hand); otherwise its game ranges and a version of LeviLamina for the game.
  private static bool SupportsGame(CatalogFile file, string game, LoaderDb db) {
    if (file.Games.Count > 0) {
      return GameVersions.GamesInclude(file.Games, game)
          && (file.LoaderRanges.Count == 0 || db.IsEmpty
              || VersionOrder.CompatibleWithAny(file.LoaderRanges, db.Versions(game)));
    }

    if (file.GameRanges.Count > 0 && !GameVersions.SatisfiesAny(game, file.GameRanges)) {
      return false;
    }

    return file.LoaderRanges.Count == 0
        || (!db.IsEmpty && game.Length > 0
            && VersionOrder.CompatibleWithAny(file.LoaderRanges, db.Versions(game)));
  }

  /// The versions of LeviLamina of db that satisfy ranges, stable ones first, then newest
  /// first.
  private static List<string> SetupLoaders(IReadOnlyCollection<string> ranges, LoaderDb db) {
    List<string> loaders = [];
    foreach (string game in db.GameVersions()) {
      foreach (string v in db.VersionsOf(game)) {
        if (!loaders.Contains(v) && VersionOrder.Compatible(v, ranges)) {
          loaders.Add(v);
        }
      }
    }

    return [
      .. loaders.OrderBy(v => VersionOrder.IsStable(v) ? 0 : 1)
          .ThenByDescending(v => v, Comparer<string>.Create(VersionOrder.CompareSemverLike)),
    ];
  }

  /// SemVer precedence when both are SemVer versions, a dotted compare otherwise.
  private static int ComparePlanVersions(string a, string b) =>
      VersionOrder.IsSemver(a) && VersionOrder.IsSemver(b)
          ? VersionOrder.CompareSemverLike(a, b)
          : VersionOrder.CompareVersions(a, b);
}
