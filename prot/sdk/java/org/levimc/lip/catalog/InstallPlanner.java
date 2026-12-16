// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import java.util.List;

/**
 * Installing from the catalogue (prot/lip-catalog.7.scd, "Installing from the catalogue" and "Setting up an instance"): what a
 * launcher installs for a variant of a mod, with which LeviLamina, and the game and LeviLamina of a new instance for a
 * modpack. The blockers are error codes of the launchers; LeviLauncher for Android checks the platform of the build
 * too ({@link #BLOCK_NO_ANDROID_BUILD}).
 */
public final class InstallPlanner {
    private InstallPlanner() { throw new UnsupportedOperationException(); }

    public static final class Input {
        public Input() { throw new UnsupportedOperationException(); }

        public CatalogModels.Variant variant() { throw new UnsupportedOperationException(); }
        /** Sets {@link #variant()}; this input. */
        public Input variant(CatalogModels.Variant variant) { throw new UnsupportedOperationException(); }

        public String version() { throw new UnsupportedOperationException(); }
        /** Sets {@link #version()}; this input. */
        public Input version(String version) { throw new UnsupportedOperationException(); }

        public String gameVersion() { throw new UnsupportedOperationException(); }
        /** Sets {@link #gameVersion()}; this input. */
        public Input gameVersion(String gameVersion) { throw new UnsupportedOperationException(); }

        public LoaderDb db() { throw new UnsupportedOperationException(); }
        /** Sets {@link #db()}; this input. */
        public Input db(LoaderDb db) { throw new UnsupportedOperationException(); }

        public CatalogModels.InstallState loader() { throw new UnsupportedOperationException(); }
        /** Sets {@link #loader()}; this input. */
        public Input loader(CatalogModels.InstallState loader) { throw new UnsupportedOperationException(); }

        public CatalogModels.InstallState pkg() { throw new UnsupportedOperationException(); }
        /** Sets {@link #pkg()}; this input. */
        public Input pkg(CatalogModels.InstallState pkg) { throw new UnsupportedOperationException(); }

        public String loaderVersion() { throw new UnsupportedOperationException(); }
        /** Sets {@link #loaderVersion()}; this input. */
        public Input loaderVersion(String loaderVersion) { throw new UnsupportedOperationException(); }

        /** The platform of the instance (a runtime identifier); required. */
        public String rid() { throw new UnsupportedOperationException(); }
        /** Sets {@link #rid()}; this input. */
        public Input rid(String rid) { throw new UnsupportedOperationException(); }
    }

    public static final class Plan {
        private Plan() { throw new UnsupportedOperationException(); }

        public String gameVersion() { throw new UnsupportedOperationException(); }

        public String version() { throw new UnsupportedOperationException(); }

        public CatalogModels.PackageFile file() { throw new UnsupportedOperationException(); }

        public boolean requiresLoader() { throw new UnsupportedOperationException(); }

        /** Whether the version has a game dependency (on the client game), which the instance's game must satisfy. */
        public boolean requiresGame() { throw new UnsupportedOperationException(); }

        public boolean gameCompatible() { throw new UnsupportedOperationException(); }

        public List<String> supportedGames() { throw new UnsupportedOperationException(); }

        public boolean loaderCompatible() { throw new UnsupportedOperationException(); }

        public boolean needsLoader() { throw new UnsupportedOperationException(); }

        public boolean replacesLoader() { throw new UnsupportedOperationException(); }

        public boolean loaderDowngrade() { throw new UnsupportedOperationException(); }

        public List<String> loaderOptions() { throw new UnsupportedOperationException(); }

        public String loaderVersion() { throw new UnsupportedOperationException(); }

        public String installedLoader() { throw new UnsupportedOperationException(); }

        public String action() { throw new UnsupportedOperationException(); }

        public String installedVersion() { throw new UnsupportedOperationException(); }

        public String blocker() { throw new UnsupportedOperationException(); }

        public CatalogModels.Availability availability() { throw new UnsupportedOperationException(); }

        public boolean needsConfirm() { throw new UnsupportedOperationException(); }
    }

    /** The game and the LeviLamina of a new instance on which a modpack version runs. */
    public static final class SetupTarget<R extends GameRelease> {
        private SetupTarget() { throw new UnsupportedOperationException(); }

        /** The release of the game to download and import. */
        public R game() { throw new UnsupportedOperationException(); }

        /** That game as the loader list writes it ("1.21.132.01"); the release's version name when no LeviLamina is needed. */
        public String gameKey() { throw new UnsupportedOperationException(); }

        /** The LeviLamina to install on it; "" when the modpack needs none (it only depends on the client game). */
        public String loaderVersion() { throw new UnsupportedOperationException(); }

        /** Whether a LeviLamina is installed on the new instance. */
        public boolean needsLoader() { throw new UnsupportedOperationException(); }
    }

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

    /**
     * Whether a version fits an instance: the instance's game satisfies its game dependency (when the game is known),
     * and its LeviLamina ranges fit the installed LeviLamina when there is one, else a LeviLamina the loader list has
     * for the instance's game. True when it needs no LeviLamina, or when neither is known.
     */
    public static boolean fitsLoader(CatalogModels.PackageFile f, String installedLoader, LoaderDb db, String gameVersion) { throw new UnsupportedOperationException(); }

    /**
     * The game and LeviLamina of a new instance for a modpack version, as lip sets up the game and the loader of a
     * pack (prot/lip-catalog.7.scd, "Setting up an instance"). With LeviLamina ranges: the first pair found by searching the
     * LeviLamina versions of the loader list db that satisfy them, stable ones first and then newest first, and taking
     * for each the newest game db has it for that satisfies every game range and is a release among releases. With game
     * ranges only (its game dependency, the client game): the newest release among releases that satisfies every one
     * of them, and no LeviLamina. Null for a version that is no modpack, that names neither, or when there is none.
     * The releases a launcher can set up are the versions of the client of the platform of the instance that are not
     * previews ({@link ClientVersions}).
     */
    public static <R extends GameRelease> SetupTarget<R> setupTarget(CatalogModels.PackageFile f, LoaderDb db, List<R> releases) { throw new UnsupportedOperationException(); }

    /** The setup target of a modpack without a game dependency whose LeviLamina dependencies have the ranges llRanges. */
    public static <R extends GameRelease> SetupTarget<R> setupTarget(List<String> llRanges, LoaderDb db, List<R> releases) { throw new UnsupportedOperationException(); }

    /**
     * The setup target of a modpack whose LeviLamina dependencies have the ranges llRanges and whose game dependency
     * has the ranges gameRanges (either may be empty, not both), such as a modpack file imported.
     */
    public static <R extends GameRelease> SetupTarget<R> setupTarget(List<String> llRanges, List<String> gameRanges, LoaderDb db, List<R> releases) { throw new UnsupportedOperationException(); }

    public static Plan decide(Input in) { throw new UnsupportedOperationException(); }
}
