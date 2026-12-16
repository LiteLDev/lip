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

/**
 * A package manager for one workspace (a game instance directory) that follows the lip protocol: install,
 * update and uninstall (cli 5.1-5.3) as atomic operations (workspace 7.4), recovery of interrupted ones,
 * and the state of the workspace. Side {@code client}; platform (RID) as the state file records it, else the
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
         * the host to install no game. It reads no archive that resolution does not need: a LiteLDev package is planned
         * from the catalogue.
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
         * The version of the game that the host is asked to install before the transaction (the game of the workspace
         * does not satisfy a virtual dependency of the solution, or an argument names the game): the newest release of
         * the platform's list of client versions on levimc.org that satisfies every range, or the one version an exact
         * range names; null when none. A failed transaction after it leaves the new game in place.
         */
        public String game;

        /** The build hint of that game (the variant of a {@code bds#<hint>} dependency), or "". */
        public String gameBuildHint;

        /** Whether the host is asked to uninstall the game after the transaction (an argument of uninstall names it). */
        public boolean gameUninstall;

        public boolean isEmpty() { throw new UnsupportedOperationException(); }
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

        public final String commit;

        public final boolean explicit;

        /** Whether its source is a remote repository (a GitHub id, curseforge.com/*, LeviLamina), not a file or URL. */
        public final boolean remote;

        public final List<String> files;

        public final JsonObject manifest;

        /** The dependencies of its entry ("id" or "id#variant" to range). */
        public Map<String, String> deps() { throw new UnsupportedOperationException(); }

        /** The mod name, from the {@code mods/<name>/manifest.json} it owns; or null. */
        public String modName() { throw new UnsupportedOperationException(); }
    }

    public static final String SIDE = "client";

    /** {@code defaultGithubProxy} (or null) applies when config.toml sets no {@code github_proxy}. */
    public PackageEngine(File workspace, Config config, OkHttpClient client, String devicePlatform, String defaultGithubProxy) { throw new UnsupportedOperationException(); }

    /** {@code layout} (or null for none) is where the Bedrock content of packages goes. */
    public PackageEngine(File workspace, Config config, OkHttpClient client, String devicePlatform, String defaultGithubProxy, BedrockLayout layout) { throw new UnsupportedOperationException(); }

    /** Sets how the engine reads the CurseForge API (null: packages of CurseForge cannot be resolved); returns this. */
    public PackageEngine curseForge(CurseForge.Reader reader) { throw new UnsupportedOperationException(); }

    /**
     * Sets the host's game of the workspace (prot/lip-package.7.scd, "Dependency kinds"): what satisfies the virtual
     * dependencies {@code github.com/LiteLDev/minecraft} and its alias {@code github.com/LiteLDev/bds}, and what installs
     * the game they need; returns this. Without one, a virtual dependency is taken as satisfied, with a warning, and an
     * argument that names the game is {@code NO_PACKAGE_FOUND}.
     */
    public PackageEngine gameProvider(GameProvider provider) { throw new UnsupportedOperationException(); }

    /** Sets what runs hook commands (null: none runs, and an operation that would run one fails); returns this. */
    public PackageEngine commandRunner(CommandRunner runner) { throw new UnsupportedOperationException(); }

    /** Sets who confirms hook commands (null: yes to all, as lip without a terminal); returns this. */
    public PackageEngine confirmer(Confirmer confirmer) { throw new UnsupportedOperationException(); }

    /** {@code url} through the GitHub proxy {@code proxy} when it is a GitHub request; else null. */
    public static String githubProxied(String proxy, String url) { throw new UnsupportedOperationException(); }

    public static boolean hasJournal(File workspace) { throw new UnsupportedOperationException(); }

    /** What {@code action} would do, as a dry run of it ({@link Options#dryRun}) returns it; changes nothing. */
    public Plan plan(Action action, List<String> args, Options options, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Installs packages; each becomes explicitly installed (cli 5.1). The versions of an id below
     * {@code github.com/LiteLDev/} come from {@code https://levimc.org/api/v5/mods/<id>/index.json} only; its archive is
     * read from the commit of its version tag. An argument that names the game asks the host for it.
     */
    public Plan install(List<String> sources, Options options, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /** Updates the installed packages the sources name, or every explicitly installed one without any (cli 5.3). */
    public Plan update(List<String> sources, Options options, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Uninstalls explicitly installed packages by identity, with the dependencies nothing else needs (cli 5.2); an
     * argument that names the game asks the host to uninstall it after the transaction.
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

    public boolean importLocalMod(String folder, File source, Predicate<String> replace, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /** Releases the content-package record before a confirmed deletion of the entire mod folder. */
    public boolean releaseLocalMod(String folder, Cancel cancel, Reporter reporter) throws PackageException { throw new UnsupportedOperationException(); }

    /** The state file, read without the lock (workspace 7.2); a tooth_lock.json is read without commits. */
    public State state() throws PackageException { throw new UnsupportedOperationException(); }

    /** Null when {@code data} is a valid {@code lip.toml}, else why not (as lip words it). */
    public static String checkPackageFile(byte[] data) { throw new UnsupportedOperationException(); }

    /**
     * Reads the package file of a ZIP archive or directory {@code archive} (lip.toml or tooth.json) and its entry of
     * the default variant for (client, {@code platform}); an archive that is not a package is {@code INVALID_PACKAGE}.
     */
    public static PackageInfo readPackage(File archive, String platform) throws PackageException { throw new UnsupportedOperationException(); }
}
