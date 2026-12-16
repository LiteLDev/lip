package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;

/**
 * Installing from the catalogue (lip-catalog(7), "Installing from the catalogue" and "Setting up an instance"): what a
 * launcher installs for a variant of a mod, with which LeviLamina, and the game and LeviLamina of a new instance for a
 * modpack. The blockers are error codes of the launchers; LeviLauncher for Android checks the platform of the build
 * too ({@link #BLOCK_NO_ANDROID_BUILD}).
 */
public final class InstallPlanner {
    public static final String ACTION_INSTALL = "install";
    public static final String ACTION_UPGRADE = "upgrade";
    public static final String ACTION_DOWNGRADE = "downgrade";
    public static final String ACTION_REINSTALL = "reinstall";
    public static final String ACTION_PROMOTE = "promote";

    public static final String BLOCK_LOADER_DB_UNAVAILABLE = "ERR_FETCH_LL_DB";
    public static final String BLOCK_GAME_UNSUPPORTED = "ERR_PKG_GAME_VERSION_UNSUPPORTED";
    public static final String BLOCK_LOADER_CHECK_FAILED = "ERR_PKG_QUERY_FAILED";
    public static final String BLOCK_NO_COMPATIBLE_LOADER = "ERR_LL_NO_COMPATIBLE_VERSION";
    public static final String BLOCK_LOADER_VERSION_INVALID = "ERR_LL_VERSION_UNSUPPORTED";
    public static final String BLOCK_VERSION_NOT_FOUND = "ERR_PKG_VERSION_NOT_FOUND";
    /** The version has client entries, but none for the platform of the instance. */
    public static final String BLOCK_NO_ANDROID_BUILD = "ERR_PKG_NO_ANDROID_BUILD";

    private InstallPlanner() {
    }

    public static final class Input {
        CatalogModels.Variant variant;
        public CatalogModels.Variant variant() {
            return variant;
        }
        /** Sets {@link #variant()}; this input. */
        public Input variant(CatalogModels.Variant variant) {
            this.variant = variant;
            return this;
        }
        String version = "";
        public String version() {
            return version;
        }
        /** Sets {@link #version()}; this input. */
        public Input version(String version) {
            this.version = version;
            return this;
        }
        String gameVersion = "";
        public String gameVersion() {
            return gameVersion;
        }
        /** Sets {@link #gameVersion()}; this input. */
        public Input gameVersion(String gameVersion) {
            this.gameVersion = gameVersion;
            return this;
        }
        LoaderDb db;
        public LoaderDb db() {
            return db;
        }
        /** Sets {@link #db()}; this input. */
        public Input db(LoaderDb db) {
            this.db = db;
            return this;
        }
        CatalogModels.InstallState loader = CatalogModels.InstallState.NOT_INSTALLED;
        public CatalogModels.InstallState loader() {
            return loader;
        }
        /** Sets {@link #loader()}; this input. */
        public Input loader(CatalogModels.InstallState loader) {
            this.loader = loader;
            return this;
        }
        CatalogModels.InstallState pkg = CatalogModels.InstallState.NOT_INSTALLED;
        public CatalogModels.InstallState pkg() {
            return pkg;
        }
        /** Sets {@link #pkg()}; this input. */
        public Input pkg(CatalogModels.InstallState pkg) {
            this.pkg = pkg;
            return this;
        }
        String loaderVersion = "";
        public String loaderVersion() {
            return loaderVersion;
        }
        /** Sets {@link #loaderVersion()}; this input. */
        public Input loaderVersion(String loaderVersion) {
            this.loaderVersion = loaderVersion;
            return this;
        }
        String rid;
        /** The platform of the instance (a runtime identifier); required. */
        public String rid() {
            return rid;
        }
        /** Sets {@link #rid()}; this input. */
        public Input rid(String rid) {
            this.rid = rid;
            return this;
        }

        boolean hasDb() {
            return db != null && !db.isEmpty();
        }

        /**
         * Whether f runs on the game: the game is one of the catalogue's games of f, else satisfies its game
         * dependency (the client game); and the loader list has a LeviLamina for the game that its LeviLamina ranges
         * allow. True when it names neither.
         */
        boolean supportsGame(CatalogModels.PackageFile f, String game) {
            if (CatalogModels.Versions.namesGame(f) && (game.isEmpty() || !CatalogModels.Versions.runsOn(f, game))) {
                return false;
            }
            if (f.llRanges.isEmpty()) {
                return true;
            }
            if (!hasDb() || game.isEmpty()) {
                return false;
            }
            return CatalogModels.Versions.supportedGameVersions(f.llRanges, db).contains(game);
        }
    }

    public static final class Plan {
        final String gameVersion;
        public String gameVersion() {
            return gameVersion;
        }
        final String version;
        public String version() {
            return version;
        }
        final CatalogModels.PackageFile file;
        public CatalogModels.PackageFile file() {
            return file;
        }
        final boolean requiresLoader;
        public boolean requiresLoader() {
            return requiresLoader;
        }
        final boolean requiresGame;
        /** Whether the version has a game dependency (on the client game), which the instance's game must satisfy. */
        public boolean requiresGame() {
            return requiresGame;
        }
        final boolean gameCompatible;
        public boolean gameCompatible() {
            return gameCompatible;
        }
        final List<String> supportedGames;
        public List<String> supportedGames() {
            return supportedGames;
        }
        final boolean loaderCompatible;
        public boolean loaderCompatible() {
            return loaderCompatible;
        }
        final boolean needsLoader;
        public boolean needsLoader() {
            return needsLoader;
        }
        final boolean replacesLoader;
        public boolean replacesLoader() {
            return replacesLoader;
        }
        final boolean loaderDowngrade;
        public boolean loaderDowngrade() {
            return loaderDowngrade;
        }
        final List<String> loaderOptions;
        public List<String> loaderOptions() {
            return loaderOptions;
        }
        final String loaderVersion;
        public String loaderVersion() {
            return loaderVersion;
        }
        final String installedLoader;
        public String installedLoader() {
            return installedLoader;
        }
        final String action;
        public String action() {
            return action;
        }
        final String installedVersion;
        public String installedVersion() {
            return installedVersion;
        }
        final String blocker;
        public String blocker() {
            return blocker;
        }
        final CatalogModels.Availability availability;
        public CatalogModels.Availability availability() {
            return availability;
        }
        final boolean needsConfirm;
        public boolean needsConfirm() {
            return needsConfirm;
        }

        private Plan(Builder b) {
            gameVersion = b.gameVersion;
            version = b.version;
            file = b.file;
            requiresLoader = b.requiresLoader;
            requiresGame = b.requiresGame;
            gameCompatible = b.gameCompatible;
            supportedGames = Collections.unmodifiableList(b.supportedGames);
            loaderCompatible = b.loaderCompatible;
            needsLoader = b.needsLoader;
            replacesLoader = b.replacesLoader;
            loaderDowngrade = b.loaderDowngrade;
            loaderOptions = Collections.unmodifiableList(b.loaderOptions);
            loaderVersion = b.loaderVersion;
            installedLoader = b.installedLoader;
            action = b.action;
            installedVersion = b.installedVersion;
            blocker = b.blocker;
            availability = b.availability;
            needsConfirm = b.availability == CatalogModels.Availability.UNKNOWN && b.blocker.isEmpty();
        }
    }

    private static final class Builder {
        String gameVersion = "";
        String version = "";
        CatalogModels.PackageFile file;
        boolean requiresLoader;
        boolean requiresGame;
        boolean gameCompatible;
        List<String> supportedGames = new ArrayList<>();
        boolean loaderCompatible;
        boolean needsLoader;
        boolean replacesLoader;
        boolean loaderDowngrade;
        List<String> loaderOptions = new ArrayList<>();
        String loaderVersion = "";
        String installedLoader = "";
        String action = "";
        String installedVersion = "";
        String blocker = "";
        CatalogModels.Availability availability;
    }

    private interface FilePredicate {
        boolean test(CatalogModels.PackageFile f);
    }

    private static CatalogModels.PackageFile first(List<CatalogModels.PackageFile> files, FilePredicate p) {
        for (CatalogModels.PackageFile f : files) {
            if (p.test(f)) {
                return f;
            }
        }
        return null;
    }

    /** The game of the loader list equal to an instance's game version (gameVersion itself when the list has none). */
    static String resolveGame(LoaderDb db, String gameVersion) {
        String requested = CatalogModels.Versions.normalizeSemverInput(gameVersion);
        if (db != null && !db.isEmpty() && !requested.isEmpty() && !requested.equalsIgnoreCase("latest")
                && !db.asMap().containsKey(requested)) {
            // An instance's versionName ("1.21.132.1") names a game of the loader list ("1.21.132.01").
            String key = db.resolveGame(requested);
            if (key != null) {
                return key;
            }
        }
        return requested;
    }

    /**
     * Whether a version fits an instance: the instance's game satisfies its game dependency (when the game is known),
     * and its LeviLamina ranges fit the installed LeviLamina when there is one, else a LeviLamina the loader list has
     * for the instance's game. True when it needs no LeviLamina, or when neither is known.
     */
    public static boolean fitsLoader(CatalogModels.PackageFile f, String installedLoader, LoaderDb db,
                                     String gameVersion) {
        String instanceGame = CatalogModels.Versions.normalizeSemverInput(gameVersion);
        if (!instanceGame.isEmpty() && !CatalogModels.Versions.runsOn(f, instanceGame)) {
            return false;
        }
        if (f.llRanges.isEmpty()) {
            return true;
        }
        String ll = CatalogStrings.trim(installedLoader);
        if (!ll.isEmpty()) {
            return CatalogModels.Versions.compatible(ll, f.llRanges);
        }
        String game = resolveGame(db, gameVersion);
        if (db == null || db.isEmpty() || game.isEmpty()) {
            return true;
        }
        return CatalogModels.Versions.compatibleWithAny(f.llRanges, db.versions(game));
    }

    /** The game and the LeviLamina of a new instance on which a modpack version runs. */
    public static final class SetupTarget<R extends GameRelease> {
        final R game;
        /** The release of the game to download and import. */
        public R game() {
            return game;
        }
        final String gameKey;
        /** That game as the loader list writes it ("1.21.132.01"); the release's version name when no LeviLamina is needed. */
        public String gameKey() {
            return gameKey;
        }
        final String loaderVersion;
        /** The LeviLamina to install on it; "" when the modpack needs none (it only depends on the client game). */
        public String loaderVersion() {
            return loaderVersion;
        }

        SetupTarget(R game, String gameKey, String loaderVersion) {
            this.game = game;
            this.gameKey = gameKey;
            this.loaderVersion = loaderVersion;
        }

        /** Whether a LeviLamina is installed on the new instance. */
        public boolean needsLoader() {
            return !loaderVersion.isEmpty();
        }

        @Override
        public String toString() {
            return "SetupTarget{" + game.versionName() + ", ll=" + loaderVersion + "}";
        }
    }

    /**
     * The game and LeviLamina of a new instance for a modpack version, as lip sets up the game and the loader of a
     * pack (lip-catalog(7), "Setting up an instance"). With LeviLamina ranges: the first pair found by searching the
     * LeviLamina versions of the loader list db that satisfy them, stable ones first and then newest first, and taking
     * for each the newest game db has it for that satisfies every game range and is a release among releases. With game
     * ranges only (its game dependency, the client game): the newest release among releases that satisfies every one
     * of them, and no LeviLamina. Null for a version that is no modpack, that names neither, or when there is none.
     * The releases a launcher can set up are the versions of the client of the platform of the instance that are not
     * previews ({@link ClientVersions}).
     */
    public static <R extends GameRelease> SetupTarget<R> setupTarget(CatalogModels.PackageFile f, LoaderDb db, List<R> releases) {
        if (f == null || !f.modpack) return null;
        if (f.catalogGames != null) {
            // The catalogue's games, derived along the dependencies, take the place of the modpack's own game ranges.
            return setupTarget(f.llRanges, g -> CatalogModels.Versions.inCatalogGames(g, f.catalogGames), true, db, releases);
        }
        return setupTarget(f.llRanges, f.gameRanges, db, releases);
    }

    /** The setup target of a modpack without a game dependency whose LeviLamina dependencies have the ranges llRanges. */
    public static <R extends GameRelease> SetupTarget<R> setupTarget(List<String> llRanges, LoaderDb db, List<R> releases) {
        return setupTarget(llRanges, Collections.<String>emptyList(), db, releases);
    }

    /**
     * The setup target of a modpack whose LeviLamina dependencies have the ranges llRanges and whose game dependency
     * has the ranges gameRanges (either may be empty, not both), such as a modpack file imported.
     */
    public static <R extends GameRelease> SetupTarget<R> setupTarget(List<String> llRanges, List<String> gameRanges, LoaderDb db,
                                                                     List<R> releases) {
        // Every game range must be satisfied, as lip sets up a pack (lip-catalog(7), "Setting up an instance").
        return setupTarget(llRanges, g -> CatalogModels.Versions.gameCompatibleAll(g, gameRanges),
                gameRanges != null && !gameRanges.isEmpty(), db, releases);
    }

    /** The setup target by LeviLamina ranges and a game condition gameOk (byGame: whether it names one). */
    private static <R extends GameRelease> SetupTarget<R> setupTarget(List<String> llRanges, java.util.function.Predicate<String> gameOk,
                                                                      boolean byGame, LoaderDb db, List<R> releases) {
        boolean byLoader = llRanges != null && !llRanges.isEmpty();
        if (releases == null || !byLoader && !byGame) {
            return null;
        }
        if (!byLoader) {
            return newestRelease(gameOk, releases);
        }
        if (db == null || db.isEmpty()) {
            return null;
        }
        List<String> games = new ArrayList<>();
        for (String g : db.gameVersions()) {
            if (gameOk.test(g)) games.add(g);
        }
        Set<String> seen = new LinkedHashSet<>();
        for (String g : games) {
            for (String v : db.versions(g)) {
                if (CatalogModels.Versions.compatible(v, llRanges)) seen.add(v);
            }
        }
        List<String> loaders = new ArrayList<>(seen);
        loaders.sort((a, b) -> {
            boolean sa = CatalogModels.Versions.isStable(a), sb = CatalogModels.Versions.isStable(b);
            if (sa != sb) return sa ? -1 : 1;
            return -CatalogModels.Versions.compare(a, b);
        });
        for (String ll : loaders) {
            for (String g : games) {
                if (!db.versions(g).contains(ll)) continue;
                R release = release(g, releases);
                if (release != null) return new SetupTarget<>(release, g, ll);
            }
        }
        return null;
    }

    /** The newest release (not a beta) among releases whose game gameOk allows, without LeviLamina; or null. */
    private static <R extends GameRelease> SetupTarget<R> newestRelease(java.util.function.Predicate<String> gameOk, List<R> releases) {
        R best = null;
        for (R r : releases) {
            if (!GameReleases.isRelease(r) || !gameOk.test(r.versionName())) continue;
            if (best == null || GameReleases.compareNewestFirst(r, best) < 0) best = r;
        }
        return best == null ? null : new SetupTarget<>(best, best.versionName(), "");
    }

    /** The newest release (not a beta) among releases that is equal to the game g of the loader list. */
    private static <R extends GameRelease> R release(String g, List<R> releases) {
        R best = null;
        for (R r : releases) {
            if (!GameReleases.isRelease(r) || !LoaderDb.gamesEqual(r.versionName(), g)) continue;
            if (best == null || r.versionCode() > best.versionCode()) best = r;
        }
        return best;
    }

    public static Plan decide(Input in) {
        if (in.rid == null || in.rid.trim().isEmpty()) throw new IllegalArgumentException("no platform (Input.rid)");
        String rid = in.rid.trim();
        String game = resolveGame(in.db, in.gameVersion);
        List<CatalogModels.PackageFile> files = new ArrayList<>();
        if (in.variant != null) {
            files.addAll(in.variant.sortedFiles());
        }
        Builder p = new Builder();
        p.gameVersion = game;
        CatalogModels.InstallState loader = in.loader == null ? CatalogModels.InstallState.NOT_INSTALLED : in.loader;
        CatalogModels.InstallState pkg = in.pkg == null ? CatalogModels.InstallState.NOT_INSTALLED : in.pkg;
        String installedLoader = loader.installed ? CatalogStrings.trim(loader.installedVersion) : "";
        CatalogModels.PackageFile file = null;
        String want = CatalogStrings.trim(in.version);
        if (!want.isEmpty()) {
            String w = CatalogModels.Versions.normalizeSemverInput(want);
            file = first(files, f -> CatalogModels.Versions.normalizeSemverInput(f.version).equalsIgnoreCase(w));
            if (file == null) {
                p.version = want;
                p.blocker = BLOCK_VERSION_NOT_FOUND;
                return new Plan(p);
            }
        } else {
            // Prefer a stable release, so a pre-release the dotted order ranks
            // above its own release (1.0.0-rc.1 > 1.0.0) is not picked; and a
            // build for this platform over one with no declared platform. A version the installed
            // LeviLamina accepts comes first, so a newer one needing another LeviLamina is not offered over it.
            for (boolean fitInstalled : new boolean[]{true, false}) {
                for (CatalogModels.Availability tier : new CatalogModels.Availability[]{CatalogModels.Availability.AVAILABLE, CatalogModels.Availability.UNKNOWN}) {
                    FilePredicate fits = f -> f.availability(rid) == tier && in.supportsGame(f, game)
                            && (!fitInstalled || fitsLoader(f, installedLoader, null, ""));
                    file = first(files, f -> fits.test(f) && CatalogModels.Versions.isStable(f.version));
                    if (file == null) {
                        file = first(files, fits);
                    }
                    if (file != null) {
                        break;
                    }
                }
                if (file != null) {
                    break;
                }
            }
            if (file == null) {
                file = first(files, f -> f.availability(rid) != CatalogModels.Availability.UNAVAILABLE);
            }
            if (file == null && !files.isEmpty()) {
                file = files.get(0);
            }
            if (file == null) {
                p.blocker = BLOCK_VERSION_NOT_FOUND;
                return new Plan(p);
            }
        }
        p.file = file;
        p.version = file.version;
        p.availability = file.availability(rid);
        p.requiresLoader = !file.llRanges.isEmpty();
        p.requiresGame = CatalogModels.Versions.namesGame(file);
        p.gameCompatible = in.supportsGame(file, game);
        if (p.requiresLoader && in.hasDb()) {
            p.supportedGames = CatalogModels.Versions.supportedGameVersionsOf(file, in.db);
        }
        p.installedLoader = CatalogStrings.trim(loader.installedVersion);
        boolean llInstalled = loader.installed;
        p.loaderCompatible = llInstalled && !p.installedLoader.isEmpty()
                && CatalogModels.Versions.compatible(p.installedLoader, file.llRanges);
        boolean checkFailed = p.requiresLoader && !llInstalled && !CatalogStrings.trim(loader.error).isEmpty();
        p.needsLoader = p.requiresLoader && !checkFailed && !p.loaderCompatible;
        p.replacesLoader = p.needsLoader && llInstalled;
        if (p.requiresLoader && !game.isEmpty() && in.hasDb()) {
            for (String v : in.db.versions(game)) {
                if (CatalogModels.Versions.compatible(v, file.llRanges)) {
                    p.loaderOptions.add(v);
                }
            }
            // The loader choices, the newest first (lip-catalog(7), "Installing from the catalogue").
            p.loaderOptions.sort((a, b) -> -CatalogModels.Versions.compare(a, b));
        }
        if (p.needsLoader) {
            String wantLoader = CatalogStrings.trim(in.loaderVersion);
            if (!wantLoader.isEmpty()) {
                for (String v : p.loaderOptions) {
                    if (CatalogModels.Versions.normalizeSemverInput(v).equalsIgnoreCase(
                            CatalogModels.Versions.normalizeSemverInput(wantLoader))) {
                        p.loaderVersion = v;
                    }
                }
            } else {
                for (String v : p.loaderOptions) {
                    if (!CatalogModels.Versions.isPrerelease(v)) {
                        p.loaderVersion = v;
                        break;
                    }
                }
                if (p.loaderVersion.isEmpty() && !p.loaderOptions.isEmpty()) {
                    p.loaderVersion = p.loaderOptions.get(0);
                }
            }
            p.loaderDowngrade = p.replacesLoader && !p.installedLoader.isEmpty() && !p.loaderVersion.isEmpty()
                    && CatalogModels.Versions.comparePlanVersions(p.loaderVersion, p.installedLoader) < 0;
        }
        p.installedVersion = CatalogStrings.trim(pkg.installedVersion);
        if (!pkg.installed) {
            p.action = ACTION_INSTALL;
        } else if (p.installedVersion.isEmpty()) {
            p.action = ACTION_REINSTALL;
        } else {
            int d = CatalogModels.Versions.comparePlanVersions(p.version, p.installedVersion);
            if (d > 0) {
                p.action = ACTION_UPGRADE;
            } else if (d < 0) {
                p.action = ACTION_DOWNGRADE;
            } else if (!pkg.explicit) {
                p.action = ACTION_PROMOTE;
            } else {
                p.action = ACTION_REINSTALL;
            }
        }
        if (p.availability == CatalogModels.Availability.UNAVAILABLE) {
            p.blocker = BLOCK_NO_ANDROID_BUILD;
        } else if (p.requiresLoader && !in.hasDb()) {
            p.blocker = BLOCK_LOADER_DB_UNAVAILABLE;
        } else if ((p.requiresLoader || p.requiresGame) && !p.gameCompatible) {
            p.blocker = BLOCK_GAME_UNSUPPORTED;
        } else if (checkFailed) {
            p.blocker = BLOCK_LOADER_CHECK_FAILED;
        } else if (p.needsLoader && p.loaderOptions.isEmpty()) {
            p.blocker = BLOCK_NO_COMPATIBLE_LOADER;
        } else if (p.needsLoader && p.loaderVersion.isEmpty()) {
            p.blocker = BLOCK_LOADER_VERSION_INVALID;
        }
        return new Plan(p);
    }
}
