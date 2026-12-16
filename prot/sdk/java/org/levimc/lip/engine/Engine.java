// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import org.levimc.lip.Cancel;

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
public final class Engine {
    /** An operation on the packages of a workspace. */
    public enum Action {
        INSTALL,
        UPDATE,
        UNINSTALL;
    }

    /** Content to adopt: the local source of its content package and the files of the workspace it already has. */
    public static final class Adoption {
        /** The local source of its content package. */
        public String source() { throw new UnsupportedOperationException(); }

        /** The files of the workspace that the content already has, relative to the workspace. */
        public List<String> files() { throw new UnsupportedOperationException(); }

        public Adoption(String source, List<String> files) { throw new UnsupportedOperationException(); }
    }

    /** What a package archive says about itself, read without installing it. */
    public static final class PackageInfo {
        private PackageInfo() { throw new UnsupportedOperationException(); }

        /** The id of the package. */
        public String id() { throw new UnsupportedOperationException(); }

        /** The version of the package. */
        public String version() { throw new UnsupportedOperationException(); }

        /** The name of the package; "" when it has none. */
        public String name() { throw new UnsupportedOperationException(); }

        /** The description of the package; "" when it has none. */
        public String description() { throw new UnsupportedOperationException(); }

        /** Whether the archive has an entry of the default variant for (client, platform). */
        public boolean hasEntry() { throw new UnsupportedOperationException(); }

        /** Whether that entry has the fake dependency "@modpack". */
        public boolean modpack() { throw new UnsupportedOperationException(); }

        /** The dependencies of that entry ("id" or "id#variant" to range), without the fake one. */
        public Map<String, String> deps() { throw new UnsupportedOperationException(); }
    }

    /** What an operation did, or what a dry run would do (its packages to install have no files). */
    public static final class Plan {
        public Plan() { throw new UnsupportedOperationException(); }

        /** The packages that the operation installs or replaces. */
        public List<InstalledPackage> install() { throw new UnsupportedOperationException(); }

        /** The packages that the operation uninstalls. */
        public List<InstalledPackage> uninstall() { throw new UnsupportedOperationException(); }

        /** The identities that become explicitly installed. */
        public List<String> markExplicit() { throw new UnsupportedOperationException(); }

        /** The identities that are no longer explicitly installed. */
        public List<String> unmarkExplicit() { throw new UnsupportedOperationException(); }

        /**
         * The version of the game that the host is asked to install before the transaction, once the user agreed
         * ({@link Confirmer#confirmGame}): the game of the workspace does not satisfy a virtual dependency of the
         * solution, or an argument of install or update names the game. It is the most precise version (patch, else
         * release) of the build chosen from the builds of the side that levimc.org lists (prot/lip-workspace.7.scd,
         * "The game"); null when none. A failed transaction after it leaves the new game in place, and the state file
         * records it ({@code game}).
         */
        public String game() { throw new UnsupportedOperationException(); }

        /** The build hint of that game (the variant of a {@code minecraft#<hint>} dependency), or "". */
        public String gameBuildHint() { throw new UnsupportedOperationException(); }

        /**
         * Each change of the operation (prot/lip-sdk.3.scd, {@code Engine.plan}): the game it installs, the packages
         * it uninstalls, then those it installs or replaces, then those whose explicit installation alone changes.
         */
        public List<PlannedPackage> packages() { throw new UnsupportedOperationException(); }

        public boolean isEmpty() { throw new UnsupportedOperationException(); }
    }

    /** The state of a workspace (workspace 7.1). */
    public static final class State {
        private State() { throw new UnsupportedOperationException(); }

        /** The side of the workspace: "client" or "server". */
        public String side() { throw new UnsupportedOperationException(); }

        /** The platform of the workspace, such as {@code android-arm64}. */
        public String platform() { throw new UnsupportedOperationException(); }

        /** In installation order. */
        public List<InstalledPackage> packages() { throw new UnsupportedOperationException(); }

        /**
         * Reads the content of a state file ({@code .lip/state.json}, prot/state.json.5.scd) without a workspace; an invalid
         * one is {@code INVALID_WORKSPACE}.
         */
        public static State parse(byte[] stateJson) throws PackageException { throw new UnsupportedOperationException(); }
    }

    /** The default side of a workspace: an instance of a launcher. */
    public static final String SIDE = "client";

    /** {@code defaultGithubProxy} (or null) applies when config.toml sets no {@code github_proxy}. */
    public Engine(File workspace, Config config, OkHttpClient client, String devicePlatform, String defaultGithubProxy) { throw new UnsupportedOperationException(); }

    /** {@code layout} (or null for none) is where the Bedrock content of packages goes. */
    public Engine(File workspace, Config config, OkHttpClient client, String devicePlatform, String defaultGithubProxy, BedrockLayout layout) { throw new UnsupportedOperationException(); }

    /** Sets how the engine reads the CurseForge API (null: packages of CurseForge cannot be resolved); returns this. */
    public Engine curseForge(CurseForge.Reader reader) { throw new UnsupportedOperationException(); }

    /**
     * Sets the side of the workspace (prot/lip-workspace.7.scd, "Environment and layout"): {@code "client"} (the
     * default) or {@code "server"}; returns this. A server workspace without a layout given has the layout of a server
     * ({@link BedrockLayout#server()}). The game of a server comes from the builds of the server that levimc.org lists
     * ({@code mc/bds/versions/index.json}), its build hint being the variant of {@code minecraft[#windows|#linux]} or
     * the build of the platform.
     */
    public Engine side(String side) { throw new UnsupportedOperationException(); }

    /** The side of the workspace. */
    public String side() { throw new UnsupportedOperationException(); }

    /**
     * Turns the role variants of client workspaces on or off (prot/lip-workspace.7.scd, "Role variants";
     * prot/lip-sdk.3.scd, {@code legacyRoleVariants}); off by default, and never applied to a server workspace;
     * returns this. With it, a dependency of a package read from a tooth.json on {@code X#client} is satisfied by a
     * release of X read from a package file, the two are one package, installing one replaces the other, and the
     * state file records which file each package was read from ({@code x-levilauncher-read-from}).
     */
    public Engine legacyRoleVariants(boolean on) { throw new UnsupportedOperationException(); }

    /**
     * Sets the host's game of the workspace (prot/lip-package.7.scd, "Dependency kinds"): what satisfies the virtual
     * dependencies {@code github.com/LiteLDev/minecraft} and its alias {@code github.com/LiteLDev/bds}, and what installs
     * the game they need; returns this. Without one, a virtual dependency is taken as satisfied, with a warning, and an
     * argument that names the game is {@code NO_PACKAGE_FOUND}.
     */
    public Engine gameProvider(GameProvider provider) { throw new UnsupportedOperationException(); }

    /** Sets what runs hook commands (null: none runs, and an operation that would run one fails); returns this. */
    public Engine commandRunner(CommandRunner runner) { throw new UnsupportedOperationException(); }

    /** Sets who confirms hook commands and a new game (null: {@link Confirmer#UNATTENDED}: hooks run, no game is installed); returns this. */
    public Engine confirmer(Confirmer confirmer) { throw new UnsupportedOperationException(); }

    /** Sets where the messages and the progress of the operations go (null: {@link Reporter#NONE}); returns this. */
    public Engine reporter(Reporter reporter) { throw new UnsupportedOperationException(); }

    /** {@code url} through the GitHub proxy {@code proxy} when it is a GitHub request; else null. */
    public static String githubProxied(String proxy, String url) { throw new UnsupportedOperationException(); }

    /** Whether an interrupted operation left its journal in {@code workspace} (prot/journal.5.scd, "Recovery"). */
    public static boolean hasJournal(File workspace) { throw new UnsupportedOperationException(); }

    /** Whether an interrupted operation left its journal in this workspace (prot/lip-sdk.3.scd, {@code Engine.hasJournal}). */
    public boolean hasJournal(Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * What installing {@code requests} (or, with {@code update}, updating them) would do (prot/lip-sdk.3.scd,
     * {@code Engine.plan}): {@link Plan#packages()} of a dry run, which fails as the operation would.
     */
    public List<PlannedPackage> plan(List<String> requests, boolean update, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /** What {@code action} would do, as a dry run of it ({@link OperationOptions#dryRun}) returns it; changes nothing. */
    public Plan plan(Action action, List<String> args, OperationOptions options, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Installs packages; each becomes explicitly installed (cli 5.1). Every package, LiteLDev ones included, takes its
     * versions from the git version tags of its repository. An argument that names the game asks the host for it.
     */
    public Plan install(List<String> sources, OperationOptions options, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /** Updates the installed packages the sources name, or every explicitly installed one without any (cli 5.3). */
    public Plan update(List<String> sources, OperationOptions options, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Uninstalls explicitly installed packages by identity, with the dependencies nothing else needs (cli 5.2). The
     * game is never removed: an argument that names it is {@code INVALID_ARGUMENT}, and the game, its files and its
     * record in the state file stay.
     */
    public Plan uninstall(List<String> identities, OperationOptions options, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /** The explicitly and the implicitly installed packages, read as {@link #state()} reads them. */
    public InstalledList list(Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /** Deletes the cache directory (cli 5.9), reporting the stage {@code CACHE_CLEAN}. */
    public void cacheClean(Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /** Bytes of the regular files in the cache directory. */
    public long cacheSize(Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /** Recovers an interrupted operation under the workspace lock; false when there was none. */
    public boolean recover(Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Adoption (prot/lip-workspace.7.scd, "Adoption"): records content placed by hand as the explicitly installed content
     * packages of {@code adoptions}, owning the files they list, without changing any file of the workspace; only the
     * state file is written. One whose package has no entry for the workspace, whose identity is installed already or
     * one of whose files a package owns is left alone, so adopting again changes nothing. Returns the identities
     * adopted. A workspace with a tooth_lock.json and no state file is left to its first operation.
     */
    public List<String> adopt(List<Adoption> adoptions, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Adoption (prot/lip-workspace.7.scd, "Adoption"; prot/lip-sdk.3.scd, {@code Engine.adopt}): records the mods, packs
     * and worlds of the workspace that no installed package owns as explicitly installed content packages, their
     * archives kept in {@code .lip/local}, changing no other file. Returns the identities adopted.
     */
    public List<String> adopt(Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Keeps the archive of {@code p} in this workspace, at {@code .lip/local/<sha256>} (prot/lip-sdk.3.scd, "Local
     * content", {@code Engine.store}); returns that file, the package argument that installs it. The same content gives
     * the same file, written once.
     */
    public File store(LocalPackage p, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Installs the content package of the local mod at {@code path} (a mod archive or folder), by the package argument
     * of its archive in {@code .lip/local} (prot/lip-workspace.7.scd, "Content packages"; prot/lip-sdk.3.scd,
     * {@code Engine.importLocalMod}); returns its identity. When that package is explicitly installed already, it is
     * updated to the package read instead. A path that is no mod is {@code LOCAL_NOT_A_PACKAGE}.
     */
    public String importLocalMod(File path, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Uninstalls the content package of a local mod, {@code identity} (prot/lip-sdk.3.scd, {@code Engine.releaseLocalMod}),
     * as {@link #uninstall} does; its archive leaves {@code .lip/local} when nothing records it.
     */
    public void releaseLocalMod(String identity, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Copies the files of the directory {@code source} into the folder {@code mods/<folder>} of the workspace, as a mod
     * that the user put there, in one transaction: the record of the content package of the mod that owns the folder,
     * if any, is dropped first, so that the files belong to no package afterwards. A file that exists is replaced only
     * when {@code replace} says so for its path relative to {@code source}; a manifest.json disabled as
     * manifest.json.close stays disabled. False, changing nothing, when {@code folder} is not the name of a folder, or
     * the folder is owned by another package than such a content package, or by more than one, or the state file is of
     * another side or platform (prot/lip-sdk.3.scd, "Mod folders").
     */
    public boolean importModFolder(String folder, File source, Predicate<String> replace, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Drops the record of the content package of the mod that owns the folder {@code mods/<folder>}, before the user
     * deletes the whole folder. False, changing nothing, as {@link #importModFolder} says; true otherwise, also when no
     * package owns it (prot/lip-sdk.3.scd, "Mod folders").
     */
    public boolean releaseModFolder(String folder, Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * The game of the workspace (prot/lip-workspace.7.scd, "The game"; prot/lip-sdk.3.scd, {@code Engine.game}): the
     * build that the state file records when it is the game that the host's game provider reports, or there is no
     * provider; else the build of the version that the provider reports; null when there is none.
     */
    public GameVersion game(Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * The installed packages, from the state file, in installation order (prot/lip-sdk.3.scd, {@code Engine.packages});
     * the {@code ref} of lip-sdk(3) is {@link InstalledPackage#source()}.
     */
    public List<InstalledPackage> packages(Cancel cancel) throws PackageException { throw new UnsupportedOperationException(); }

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
