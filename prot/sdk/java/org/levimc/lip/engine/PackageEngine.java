// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import java.io.File;
import java.util.List;
import java.util.Map;
import java.util.function.Predicate;

import com.google.gson.JsonObject;
import okhttp3.OkHttpClient;

import org.levimc.lip.host.CommandRunner;
import org.levimc.lip.host.Confirmer;
import org.levimc.lip.host.GameProvider;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.versions.GameVersion;

/**
 * A package manager for one workspace (a game instance directory) that follows the lip protocol: install,
 * update and uninstall (cli 5.1-5.3) as atomic operations (workspace 7.4), recovery of interrupted ones,
 * and the state of the workspace, of either side ({@link #side(String)}: an instance of a launcher is a client
 * workspace, the default; a workspace of lip is a server one); platform (RID) as the state file records it, else the
 * device's. All calls block; call them off the main thread.
 */
public final class PackageEngine {
    /** An operation on the packages of a workspace. */
    public enum Action {
        INSTALL,
        UPDATE,
        UNINSTALL;
    }

    /** The options of an operation (cli 5.1-5.3); all off by default. */
    public static final class Options {
        public Options() { throw new UnsupportedOperationException(); }

        /**
         * A dry run (prot/lip.1.scd, "Dry run"): resolves and returns the plan, takes no lock, changes no file and asks
         * the host to install no game; it asks the confirmer nothing.
         */
        public Options dryRun(boolean on) { throw new UnsupportedOperationException(); }

        /** Runs no hook command (prot/lip-workspace.7.scd, "Confirming hook commands"). */
        public Options ignoreScripts(boolean on) { throw new UnsupportedOperationException(); }

        /**
         * Leaves dependencies out: installs, updates or uninstalls the packages the arguments name only, keeping every
         * other installed package, and may uninstall a package that is not explicitly installed. The workspace may then
         * miss dependencies.
         */
        public Options noDependencies(boolean on) { throw new UnsupportedOperationException(); }

        public boolean dryRun() { throw new UnsupportedOperationException(); }

        public boolean ignoreScripts() { throw new UnsupportedOperationException(); }

        public boolean noDependencies() { throw new UnsupportedOperationException(); }
    }

    /** The identities of the installed packages (cli "list"), in installation order. */
    public static final class PackageList {
        private PackageList() { throw new UnsupportedOperationException(); }

        /** Those explicitly installed. */
        public final List<String> explicit;

        /** Those installed as dependencies only. */
        public final List<String> implicit;
    }

    /** Content to adopt: the local source of its content package and the files of the workspace it already has. */
    public static final class Adoption {
        public final String source;

        public final List<String> files;

        public Adoption(String source, List<String> files) { throw new UnsupportedOperationException(); }
    }

    /** What a package archive says about itself, read without installing it. */
    public static final class PackageInfo {
        private PackageInfo() { throw new UnsupportedOperationException(); }

        public final String id;

        public final String version;

        public final String name;

        public final String description;

        /** Whether the archive has an entry of the default variant for (client, platform). */
        public final boolean hasEntry;

        /** Whether that entry has the fake dependency "@modpack". */
        public final boolean modpack;

        /** The dependencies of that entry ("id" or "id#variant" to range), without the fake one. */
        public final Map<String, String> deps;
    }

    /** What an operation did, or what a dry run would do (its packages to install have no files). */
    public static final class Plan {
        public Plan() { throw new UnsupportedOperationException(); }

        public final List<Installed> install;

        public final List<Installed> uninstall;

        public final List<String> markExplicit;

        public final List<String> unmarkExplicit;

        /**
         * The version of the game that the host is asked to install before the transaction, once the user agreed
         * ({@link Confirmer#confirmGame}): the game of the workspace does not satisfy a virtual dependency of the
         * solution, or an argument of install or update names the game. It is the most precise version (patch, else
         * release) of the build chosen from the builds of the side that levimc.org lists (prot/lip-workspace.7.scd,
         * "The game"); null when none. A failed transaction after it leaves the new game in place, and the state file
         * records it ({@code game}).
         */
        public String game;

        /** The build hint of that game (the variant of a {@code minecraft#<hint>} dependency), or "". */
        public String gameBuildHint;

        /**
         * Each change of the operation (prot/lip-sdk.3.scd, {@code Engine.plan}): the game it installs, the packages
         * it uninstalls, then those it installs or replaces, then those whose explicit installation alone changes.
         */
        public final List<PlannedPackage> packages;

        public boolean isEmpty() { throw new UnsupportedOperationException(); }
    }

    /** One change of an operation (prot/lip-sdk.3.scd, {@code PlannedPackage}). */
    public static final class PlannedPackage {
        private PlannedPackage() { throw new UnsupportedOperationException(); }

        /** The package is installed; it was not before. */
        public static final String INSTALL = "install";

        /** The package is uninstalled. */
        public static final String UNINSTALL = "uninstall";

        /**
         * The installed package is installed again: another version, commit or source of the same identity, or its
         * content restored from its local source.
         */
        public static final String REPLACE = "replace";

        /** Only whether the package is explicitly installed changes. */
        public static final String MARK = "mark";

        /** The identity: of the package, or of the game ({@code github.com/LiteLDev/minecraft}). */
        public final String identity;

        /** The version it is installed at, or that is uninstalled. */
        public final String version;

        /** One of {@link #INSTALL}, {@link #UNINSTALL}, {@link #REPLACE} and {@link #MARK}. */
        public final String action;

        /** Whether its package file is read from a tooth.json (prot/lip-compatibility.7.scd). */
        public final boolean fromToothJson;

        /** For the game, the game installed or upgraded (null when its version is that of no build); null for a package. */
        public final GameVersion game;
    }

    /** The state of a workspace (workspace 7.1). */
    public static final class State {
        private State() { throw new UnsupportedOperationException(); }

        public final String side;

        public final String platform;

        /** In installation order. */
        public final List<Installed> packages;

        /**
         * Reads the content of a state file ({@code .lip/state.json}, prot/state.json.5.scd) without a workspace; an invalid
         * one is {@code INVALID_WORKSPACE}.
         */
        public static State parse(byte[] stateJson) throws PackageException { throw new UnsupportedOperationException(); }
    }

    /** One installed package. */
    public static final class Installed {
        private Installed() { throw new UnsupportedOperationException(); }

        public final String identity;

        public final String id;

        public final String variant;

        public final String version;

        public final String source;

        /** The {@code ref} of prot/lip-sdk.3.scd: {@link #source}. */
        public final String ref;

        public final String commit;

        public final boolean explicit;

        /** Whether its source is a remote repository (a GitHub id, curseforge.com/*, LeviLamina), not a file or URL. */
        public final boolean remote;

        public final List<String> files;

        public final JsonObject manifest;

        /** The {@code info.name} of its package file, or null. */
        public final String name;

        /** The {@code info.description} of its package file, or null. */
        public final String description;

        /** The {@code info.logo} of its package file (an https URL), or null. */
        public final String logo;

        /** The {@code info.tags} of its package file, empty when absent. */
        public final List<String> tags;

        /**
         * Whether its package file was read from a tooth.json, as the state file records it
         * ({@code x-levilauncher-read-from}, prot/state.json.5.scd, written with {@link PackageEngine#legacyRoleVariants});
         * false when it records nothing.
         */
        public final boolean fromToothJson;

        /** The dependencies of its entry ("id" or "id#variant" to range). */
        public Map<String, String> deps() { throw new UnsupportedOperationException(); }

        /** The mod name, from the {@code mods/<name>/manifest.json} it owns; or null. */
        public String modName() { throw new UnsupportedOperationException(); }
    }

    /** The default side of a workspace: an instance of a launcher. */
    public static final String SIDE = "client";

    /** {@code defaultGithubProxy} (or null) applies when config.toml sets no {@code github_proxy}. */
    public PackageEngine(File workspace, Config config, OkHttpClient client, String devicePlatform, String defaultGithubProxy) { throw new UnsupportedOperationException(); }

    /** {@code layout} (or null for none) is where the Bedrock content of packages goes. */
    public PackageEngine(File workspace, Config config, OkHttpClient client, String devicePlatform, String defaultGithubProxy, BedrockLayout layout) { throw new UnsupportedOperationException(); }

    /** Sets how the engine reads the CurseForge API (null: packages of CurseForge cannot be resolved); returns this. */
    public PackageEngine curseForge(CurseForge.Reader reader) { throw new UnsupportedOperationException(); }

    /**
     * Sets the side of the workspace (prot/lip-workspace.7.scd, "Environment and layout"): {@code "client"} (the
     * default) or {@code "server"}; returns this. A server workspace without a layout given has the layout of a server
     * ({@link BedrockLayout#server()}). The game of a server comes from the builds of the server that levimc.org lists
     * ({@code mc/bds/versions/index.json}), its build hint being the variant of {@code minecraft[#windows|#linux]} or
     * the build of the platform.
     */
    public PackageEngine side(String side) { throw new UnsupportedOperationException(); }

    /** The side of the workspace. */
    public String side() { throw new UnsupportedOperationException(); }

    /**
     * Turns the role variants of client workspaces on or off (prot/lip-workspace.7.scd, "Role variants";
     * prot/lip-sdk.3.scd, {@code legacyRoleVariants}); off by default, and never applied to a server workspace;
     * returns this. With it, a dependency of a package read from a tooth.json on {@code X#client} is satisfied by a
     * release of X read from a package file, the two are one package, installing one replaces the other, and the
     * state file records which file each package was read from ({@code x-levilauncher-read-from}).
     */
    public PackageEngine legacyRoleVariants(boolean on) { throw new UnsupportedOperationException(); }

    /**
     * Sets the host's game of the workspace (prot/lip-package.7.scd, "Dependency kinds"): what satisfies the virtual
     * dependencies {@code github.com/LiteLDev/minecraft} and its alias {@code github.com/LiteLDev/bds}, and what installs
     * the game they need; returns this. Without one, a virtual dependency is taken as satisfied, with a warning, and an
     * argument that names the game is {@code NO_PACKAGE_FOUND}.
     */
    public PackageEngine gameProvider(GameProvider provider) { throw new UnsupportedOperationException(); }

    /** Sets what runs hook commands (null: none runs, and an operation that would run one fails); returns this. */
    public PackageEngine commandRunner(CommandRunner runner) { throw new UnsupportedOperationException(); }

    /** Sets who confirms hook commands and a new game (null: {@link Confirmer#UNATTENDED}: hooks run, no game is installed); returns this. */
    public PackageEngine confirmer(Confirmer confirmer) { throw new UnsupportedOperationException(); }

    /** {@code url} through the GitHub proxy {@code proxy} when it is a GitHub request; else null. */
    public static String githubProxied(String proxy, String url) { throw new UnsupportedOperationException(); }

    /** Whether an interrupted operation left its journal in {@code workspace} (prot/journal.5.scd, "Recovery"). */
    public static boolean hasJournal(File workspace) { throw new UnsupportedOperationException(); }

    /** Whether an interrupted operation left its journal in this workspace (prot/lip-sdk.3.scd, {@code Engine.hasJournal}). */
    public boolean hasJournal() { throw new UnsupportedOperationException(); }

    /**
     * What installing {@code requests} (or, with {@code update}, updating them) would do (prot/lip-sdk.3.scd,
     * {@code Engine.plan}): {@link Plan#packages} of a dry run, which fails as the operation would.
     */
    public List<PlannedPackage> plan(List<String> requests, boolean update, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /** What {@code action} would do, as a dry run of it ({@link Options#dryRun}) returns it; changes nothing. */
    public Plan plan(Action action, List<String> args, Options options, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Installs packages; each becomes explicitly installed (cli 5.1). Every package, LiteLDev ones included, takes its
     * versions from the git version tags of its repository. An argument that names the game asks the host for it.
     */
    public Plan install(List<String> sources, Options options, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /** Updates the installed packages the sources name, or every explicitly installed one without any (cli 5.3). */
    public Plan update(List<String> sources, Options options, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Uninstalls explicitly installed packages by identity, with the dependencies nothing else needs (cli 5.2). The
     * game is never removed: an argument that names it is {@code INVALID_ARGUMENT}, and the game, its files and its
     * record in the state file stay.
     */
    public Plan uninstall(List<String> identities, Options options, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /** The explicitly and the implicitly installed packages, read as {@link #state()} reads them. */
    public PackageList list() throws PackageException { throw new UnsupportedOperationException(); }

    /** Deletes the cache directory (cli 5.9), reporting the stage {@code CACHE_CLEAN}. */
    public void cacheClean(Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /** Bytes of the regular files in the cache directory. */
    public long cacheSize() { throw new UnsupportedOperationException(); }

    /** Recovers an interrupted operation under the workspace lock; false when there was none. */
    public boolean recover(Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Adoption (prot/lip-workspace.7.scd, "Adoption"): records content placed by hand as the explicitly installed content
     * packages of {@code adoptions}, owning the files they list, without changing any file of the workspace; only the
     * state file is written. One whose package has no entry for the workspace, whose identity is installed already or
     * one of whose files a package owns is left alone, so adopting again changes nothing. Returns the identities
     * adopted. A workspace with a tooth_lock.json and no state file is left to its first operation.
     */
    public List<String> adopt(List<Adoption> adoptions, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Adoption (prot/lip-workspace.7.scd, "Adoption"; prot/lip-sdk.3.scd, {@code Engine.adopt}): records the mods, packs
     * and worlds of the workspace that no installed package owns as explicitly installed content packages, their
     * archives kept in {@code .lip/local}, changing no other file. Returns the identities adopted.
     */
    public List<String> adopt(Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /** A package read from a local path (prot/lip-sdk.3.scd, {@code LocalPackage}), which {@link #store} keeps. */
    public static final class LocalPackage {
        private LocalPackage() { throw new UnsupportedOperationException(); }

        /** The package is a LeviMC package (lip.toml or tooth.json, or a local package file), not content. */
        public static final String PACKAGE = "package";

        public final String id;

        public final String version;

        /** Its {@code info.name}: the mod name, the pack name, the level or file name; or null. */
        public final String name;

        /** {@code "mcmod"}, {@code "mcpack"}, {@code "mcaddon"}, {@code "mcworld"}, or {@link #PACKAGE}. */
        public final String type;

        /** A copy of the bytes of its package file: the lip.toml of a content package; of a LeviMC package, its lip.toml, else its tooth.json. */
        public byte[] manifest() { throw new UnsupportedOperationException(); }
    }

    /**
     * Reads the local path {@code path} (prot/lip-package.7.scd, "Local paths", "Content packages"; prot/lip-sdk.3.scd,
     * {@code engine.readLocal}): a LeviMC package, or content as its content package with an entry for (side,
     * platform). {@code LOCAL_NOT_FOUND} when it names nothing, {@code LOCAL_NOT_A_PACKAGE} when it names no package,
     * {@code INVALID_PACKAGE} when its package file is not valid.
     */
    public static LocalPackage readLocal(File path, String side, String platform) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Keeps the archive of {@code p} in this workspace, at {@code .lip/local/<sha256>} (prot/lip-sdk.3.scd, "Local
     * content", {@code Engine.store}); returns that file, the package argument that installs it. The same content gives
     * the same file, written once.
     */
    public File store(LocalPackage p) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Installs the content package of the local mod at {@code path} (a mod archive or folder), by the package argument
     * of its archive in {@code .lip/local} (prot/lip-workspace.7.scd, "Content packages"; prot/lip-sdk.3.scd,
     * {@code Engine.importLocalMod}); returns its identity. A path that is no mod is {@code LOCAL_NOT_A_PACKAGE}. Already
     * installed, it is replaced when the version differs, and stays otherwise.
     */
    public String importLocalMod(File path, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Uninstalls the content package of a local mod, {@code identity} (prot/lip-sdk.3.scd, {@code Engine.releaseLocalMod}),
     * with the dependencies nothing else needs; its archive leaves {@code .lip/local} when nothing records it. An
     * identity that is not {@code levimc.internal/mcmod/<name>} is {@code INVALID_ARGUMENT}.
     */
    public void releaseLocalMod(String identity, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Copies the files of the directory {@code source} into the folder {@code mods/<folder>} of the workspace, as a mod
     * that the user put there, in one transaction: the record of the content package of the mod that owns the folder,
     * if any, is dropped first, so that the files belong to no package afterwards. A file that exists is replaced only
     * when {@code replace} says so for its path relative to {@code source}; a manifest.json disabled as
     * manifest.json.close stays disabled. False, changing nothing, when {@code folder} is not the name of a folder, or
     * the folder is owned by another package than such a content package, or by more than one.
     */
    public boolean importModFolder(String folder, File source, Predicate<String> replace, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Drops the record of the content package of the mod that owns the folder {@code mods/<folder>}, before the user
     * deletes the whole folder. False, changing nothing, as {@link #importModFolder} says; true otherwise, also when no
     * package owns it.
     */
    public boolean releaseModFolder(String folder, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * The game of the workspace (prot/lip-workspace.7.scd, "The game"; prot/lip-sdk.3.scd, {@code Engine.game}): the
     * build that the state file records when it is the game that the host's game provider reports, or there is no
     * provider; else the build of the version that the provider reports; null when there is none.
     */
    public GameVersion game() throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * The installed packages, from the state file, in installation order (prot/lip-sdk.3.scd, {@code Engine.packages});
     * the {@code ref} of lip-sdk(3) is {@link Installed#source}.
     */
    public List<Installed> packages() throws PackageException { throw new UnsupportedOperationException(); }

    /** The state file, read without the lock (workspace 7.2); a tooth_lock.json is read without commits. */
    public State state() throws PackageException { throw new UnsupportedOperationException(); }

    /** Null when {@code data} is a valid {@code lip.toml}, else why not (as lip words it). */
    public static String checkPackageFile(byte[] data) { throw new UnsupportedOperationException(); }

    /**
     * Reads the package file of a ZIP archive or directory {@code archive} (lip.toml or tooth.json) and its entry of
     * the default variant for (client, {@code platform}); an archive that is not a package is {@code INVALID_PACKAGE}.
     */
    public static PackageInfo readPackage(File archive, String platform) throws PackageException { throw new UnsupportedOperationException(); }

    /** {@link #readPackage(File, String)} for a workspace of {@code side}. */
    public static PackageInfo readPackage(File archive, String side, String platform) throws PackageException { throw new UnsupportedOperationException(); }
}
