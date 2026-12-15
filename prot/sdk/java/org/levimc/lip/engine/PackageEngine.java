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

/**
 * A package manager for one workspace (a game instance directory) that follows the lip protocol: install,
 * update and uninstall (cli 5.1-5.3) as atomic operations (workspace 7.4), recovery of interrupted ones,
 * and the state of the workspace. Side {@code client}; platform (RID) as the state file records it, else the
 * device's. All calls block; call them off the main thread.
 */
public final class PackageEngine {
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

        /** Whether that entry has the virtual dependency "@modpack". */
        public final boolean modpack;

        /** The dependencies of that entry ("id" or "id#variant" to range), without virtual ones. */
        public final Map<String, String> deps;
    }

    /** What an operation did. */
    public static final class Plan {
        public Plan() { throw new UnsupportedOperationException(); }

        public final List<Installed> install;

        public final List<Installed> uninstall;

        public final List<String> markExplicit;

        public final List<String> unmarkExplicit;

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

    /**
     * {@code gameVersion} (or null when not known) is the version of the instance's game ("1.21.132.1"): what satisfies
     * a dependency on the client game {@code github.com/LiteLDev/minecraft}, which is never installed.
     */
    public PackageEngine(File workspace, Config config, OkHttpClient client, String devicePlatform, String defaultGithubProxy, BedrockLayout layout, String gameVersion) { throw new UnsupportedOperationException(); }

    /** Sets how the engine reads the CurseForge API (null: packages of CurseForge cannot be resolved); returns this. */
    public PackageEngine curseForge(CurseForge.Reader reader) { throw new UnsupportedOperationException(); }

    /** The platform (RID) of an Android ABI ({@code Build.SUPPORTED_ABIS[0]}). */
    public static String platformForAbi(String abi) { throw new UnsupportedOperationException(); }

    /** {@code url} through the GitHub proxy {@code proxy} when it is a GitHub request; else null. */
    public static String githubProxied(String proxy, String url) { throw new UnsupportedOperationException(); }

    public static boolean hasJournal(File workspace) { throw new UnsupportedOperationException(); }

    /** Installs packages; each becomes explicitly installed (cli 5.1). */
    public Plan install(List<String> sources, boolean ignoreScripts, Cancel cancel, Listener listener) throws PackageException { throw new UnsupportedOperationException(); }

    /** Updates the installed packages the sources name, or every explicitly installed one without any (cli 5.3). */
    public Plan update(List<String> sources, boolean ignoreScripts, Cancel cancel, Listener listener) throws PackageException { throw new UnsupportedOperationException(); }

    /** Uninstalls explicitly installed packages by identity, with the dependencies nothing else needs (cli 5.2). */
    public Plan uninstall(List<String> identities, boolean ignoreScripts, Cancel cancel, Listener listener) throws PackageException { throw new UnsupportedOperationException(); }

    /** Recovers an interrupted operation under the workspace lock; false when there was none. */
    public boolean recover(Cancel cancel, Listener listener) throws PackageException { throw new UnsupportedOperationException(); }

    /**
     * Adoption (prot/lip-workspace.7.scd, "Adoption"): records content placed by hand as the explicitly installed content
     * packages of {@code adoptions}, owning the files they list, without changing any file of the workspace; only the
     * state file is written. One whose package has no entry for the workspace, whose identity is installed already or
     * one of whose files a package owns is left alone, so adopting again changes nothing. Returns the identities
     * adopted. A workspace with a tooth_lock.json and no state file is left to its first operation.
     */
    public List<String> adopt(List<Adoption> adoptions, Cancel cancel, Listener listener) throws PackageException { throw new UnsupportedOperationException(); }

    public boolean importLocalMod(String folder, File source, Predicate<String> replace, Cancel cancel, Listener listener) throws PackageException { throw new UnsupportedOperationException(); }

    /** Releases the content-package record before a confirmed deletion of the entire mod folder. */
    public boolean releaseLocalMod(String folder, Cancel cancel, Listener listener) throws PackageException { throw new UnsupportedOperationException(); }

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
