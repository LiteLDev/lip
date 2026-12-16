package org.levimc.lip.engine;

import org.levimc.lip.host.Reporter;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.content.LocalSources;
import org.levimc.lip.host.CommandRunner;
import org.levimc.lip.host.Confirmer;
import org.levimc.lip.host.GameProvider;
import org.levimc.lip.host.HookConfirmation;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.Progress;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;

import okhttp3.OkHttpClient;

/**
 * A package manager for one workspace (a game instance directory) that follows the lip protocol: install,
 * update and uninstall (cli 5.1-5.3) as atomic operations (workspace 7.4), recovery of interrupted ones,
 * and the state of the workspace. Side {@code client}; platform (RID) as the state file records it, else the
 * device's. All calls block; call them off the main thread.
 */
public final class PackageEngine {
    public static final String SIDE = Manifest.SIDE_CLIENT;
    static final String TOOTH_LOCK = "tooth_lock.json";

    /** An operation on the packages of a workspace. */
    public enum Action { INSTALL, UPDATE, UNINSTALL }

    /** The options of an operation (cli 5.1-5.3); all off by default. */
    public static final class Options {
        private boolean dryRun, ignoreScripts, noDependencies;

        public Options() {
        }

        /**
         * A dry run (lip(1), "Dry run"): resolves and returns the plan, takes no lock, changes no file and asks the
         * host to install no game. It reads no archive that resolution does not need: a LiteLDev package is planned
         * from the catalogue.
         */
        public Options dryRun(boolean on) {
            dryRun = on;
            return this;
        }

        /** Runs no hook command (lip-workspace(7), "Confirming hook commands"). */
        public Options ignoreScripts(boolean on) {
            ignoreScripts = on;
            return this;
        }

        /**
         * Leaves dependencies out: installs, updates or uninstalls the packages the arguments name only, keeping every
         * other installed package, and may uninstall a package that is not explicitly installed. The workspace may then
         * miss dependencies.
         */
        public Options noDependencies(boolean on) {
            noDependencies = on;
            return this;
        }

        public boolean dryRun() {
            return dryRun;
        }

        public boolean ignoreScripts() {
            return ignoreScripts;
        }

        public boolean noDependencies() {
            return noDependencies;
        }
    }

    private final File root;
    private final Config config;
    private final OkHttpClient client;
    private final String devicePlatform, defaultGithubProxy;
    private final BedrockLayout layout;
    /** Reads the CurseForge API for packages curseforge.com/<project> ({@link CurseForge}); null without an API key. */
    private CurseForge.Reader curseForge;
    /** The game of the workspace, which satisfies its virtual dependencies; null when the host reports none. */
    private GameProvider gameProvider;
    /** Runs the hook commands; null when the host runs none (a hook command then fails). */
    private CommandRunner commandRunner;
    private Confirmer confirmer = Confirmer.YES;
    /** Why a workspace without a layout holds no Bedrock content. */
    static final String NO_LAYOUT = "this instance cannot hold, as where its game keeps its data is not known";

    /** {@code defaultGithubProxy} (or null) applies when config.toml sets no {@code github_proxy}. */
    public PackageEngine(File workspace, Config config, OkHttpClient client, String devicePlatform, String defaultGithubProxy) {
        this(workspace, config, client, devicePlatform, defaultGithubProxy, null);
    }

    /** {@code layout} (or null for none) is where the Bedrock content of packages goes. */
    public PackageEngine(File workspace, Config config, OkHttpClient client, String devicePlatform, String defaultGithubProxy,
                         BedrockLayout layout) {
        this.layout = layout != null ? layout : BedrockLayout.unavailable(NO_LAYOUT);
        this.root = workspace;
        this.config = config;
        this.client = client;
        this.devicePlatform = devicePlatform;
        this.defaultGithubProxy = defaultGithubProxy;
    }

    /** Sets how the engine reads the CurseForge API (null: packages of CurseForge cannot be resolved); returns this. */
    public PackageEngine curseForge(CurseForge.Reader reader) {
        this.curseForge = reader;
        return this;
    }

    /**
     * Sets the host's game of the workspace (lip-package(7), "Dependency kinds"); returns this. Without one, a virtual
     * dependency is satisfied by no game but taken as satisfied with a warning, and no game is installed.
     */
    public PackageEngine gameProvider(GameProvider provider) {
        this.gameProvider = provider;
        return this;
    }

    /** Sets what runs hook commands (null: none runs, and an operation that would run one fails); returns this. */
    public PackageEngine commandRunner(CommandRunner runner) {
        this.commandRunner = runner;
        return this;
    }

    /** Sets who confirms hook commands (null: yes to all, as lip without a terminal); returns this. */
    public PackageEngine confirmer(Confirmer confirmer) {
        this.confirmer = confirmer == null ? Confirmer.YES : confirmer;
        return this;
    }

    /** {@code url} through the GitHub proxy {@code proxy} when it is a GitHub request; else null. */
    public static String githubProxied(String proxy, String url) {
        return Http.proxied(proxy, url);
    }

    public static boolean hasJournal(File workspace) {
        return Journal.exists(workspace);
    }

    /** What {@code action} would do, as a dry run of it ({@link Options#dryRun}) returns it; changes nothing. */
    public Plan plan(Action action, List<String> args, Options options, Cancel cancel, Reporter reporter) throws PackageException {
        Options o = new Options().dryRun(true).ignoreScripts(options.ignoreScripts).noDependencies(options.noDependencies);
        return run(action, args, o, cancel, reporter);
    }

    /** Installs packages; each becomes explicitly installed (cli 5.1). */
    public Plan install(List<String> sources, Options options, Cancel cancel, Reporter reporter) throws PackageException {
        return run(Action.INSTALL, sources, options, cancel, reporter);
    }

    /** Updates the installed packages the sources name, or every explicitly installed one without any (cli 5.3). */
    public Plan update(List<String> sources, Options options, Cancel cancel, Reporter reporter) throws PackageException {
        return run(Action.UPDATE, sources, options, cancel, reporter);
    }

    /** Uninstalls explicitly installed packages by identity, with the dependencies nothing else needs (cli 5.2). */
    public Plan uninstall(List<String> identities, Options options, Cancel cancel, Reporter reporter) throws PackageException {
        return run(Action.UNINSTALL, identities, options, cancel, reporter);
    }

    /** The identities of the installed packages (cli "list"), in installation order. */
    public static final class PackageList {
        /** Those explicitly installed. */
        public final List<String> explicit;

        /** Those installed as dependencies only. */
        public final List<String> implicit;

        PackageList(List<String> explicit, List<String> implicit) {
            this.explicit = Collections.unmodifiableList(explicit);
            this.implicit = Collections.unmodifiableList(implicit);
        }
    }

    /** The explicitly and the implicitly installed packages, read as {@link #state()} reads them. */
    public PackageList list() throws PackageException {
        List<String> explicit = new ArrayList<>(), implicit = new ArrayList<>();
        for (Installed p : state().packages) (p.explicit ? explicit : implicit).add(p.identity);
        return new PackageList(explicit, implicit);
    }

    /** Deletes the cache directory (cli 5.9), reporting the stage {@code CACHE_CLEAN}. */
    public void cacheClean(Cancel cancel, Reporter reporter) throws PackageException {
        cancel.check();
        Http.progress(reporter, "cache_clean", Progress.Stage.CACHE_CLEAN, "", Progress.Unit.FILES, 0, 0, false);
        config.cacheClean();
        Http.progress(reporter, "cache_clean", Progress.Stage.CACHE_CLEAN, "", Progress.Unit.FILES, 1, 1, true);
    }

    /** Bytes of the regular files in the cache directory. */
    public long cacheSize() {
        return config.cacheSize();
    }

    /** Recovers an interrupted operation under the workspace lock; false when there was none. */
    public boolean recover(Cancel cancel, Reporter listener) throws PackageException {
        cancel.check();
        try (Journal j = Journal.lock(root, Journal.outsideRoots(layout))) {
            if (!Journal.exists(root)) return false;
            j.recover(listener);
            return true;
        }
    }

    /** Content to adopt: the local source of its content package and the files of the workspace it already has. */
    public static final class Adoption {
        public final String source;
        public final List<String> files;

        public Adoption(String source, List<String> files) {
            this.source = source;
            this.files = Collections.unmodifiableList(new ArrayList<>(files));
        }
    }

    /**
     * Adoption (lip-workspace(7), "Adoption"): records content placed by hand as the explicitly installed content
     * packages of {@code adoptions}, owning the files they list, without changing any file of the workspace; only the
     * state file is written. One whose package has no entry for the workspace, whose identity is installed already or
     * one of whose files a package owns is left alone, so adopting again changes nothing. Returns the identities
     * adopted. A workspace with a tooth_lock.json and no state file is left to its first operation.
     */
    public List<String> adopt(List<Adoption> adoptions, Cancel cancel, Reporter listener) throws PackageException {
        cancel.check();
        List<String> adopted = new ArrayList<>();
        try (Journal journal = Journal.lock(root, Journal.outsideRoots(layout))) {
            if (Journal.exists(root)) journal.recover(listener);
            File stateFile = new File(root, StateFile.PATH);
            if (!stateFile.exists() && new File(root, TOOTH_LOCK).exists()) return adopted;
            StateFile old = load(null);
            if (old == null) old = new StateFile(SIDE, devicePlatform, Collections.<StateFile.Pkg>emptyList());
            if (!old.side.equals(SIDE)) return adopted;
            Set<String> owned = new HashSet<>(), identities = new HashSet<>();
            for (StateFile.Pkg p : old.packages) {
                identities.add(Resolver.key(p.identity()));
                for (String f : p.files) owned.add(Resolver.key(f));
            }
            List<StateFile.Pkg> pkgs = new ArrayList<>(old.packages);
            for (Adoption a : adoptions) {
                cancel.check();
                Source s;
                Manifest m;
                try {
                    s = Source.parse(a.source);
                    if (s.kind != Source.Kind.LOCAL || !s.variant.isEmpty()) continue;
                    try (Archive archive = Archive.local(new File(s.location))) {
                        m = Manifest.read(archive.read(Manifest.FILE), null, SIDE, old.platform, null);
                    }
                } catch (PackageException | IOException e) {
                    listener.warning("Not adopting " + a.source + ": " + e.getMessage());
                    continue;
                }
                boolean free = m.entry("", SIDE, old.platform) != null && !identities.contains(Resolver.key(m.id));
                for (String f : a.files) free &= journal.safe(f) && !owned.contains(Resolver.key(f));
                if (!free) continue;
                pkgs.add(new StateFile.Pkg(m, "", true, s.toString(), null, a.files));
                identities.add(Resolver.key(m.id));
                for (String f : a.files) owned.add(Resolver.key(f));
                adopted.add(m.id);
            }
            if (adopted.isEmpty()) return adopted;
            try {
                TextFormats.writeAtomically(stateFile, old.with(pkgs).toJson());
            } catch (IOException e) {
                throw Journal.io("Cannot write the state file", e);
            }
            pruneLocalStore(listener);
            return adopted;
        }
    }

    public boolean importLocalMod(String folder, File source, java.util.function.Predicate<String> replace,
                                  Cancel cancel, Reporter listener) throws PackageException {
        cancel.check();
        if (!validModFolder(folder)) return false;
        try (Journal journal = Journal.lock(root, Journal.outsideRoots(layout));
             Archive archive = Archive.directory(source)) {
            if (Journal.exists(root)) journal.recover(listener);
            StateFile old = load(null);
            if (old == null) old = new StateFile(SIDE, devicePlatform, Collections.emptyList());
            StateFile next = withoutLocalModOwner(old, folder);
            if (next == null) return false;
            journal.begin();
            try {
                new Workspace(root, next.packages, journal, false, cancel, listener, layout, config.cacheDir()).importLocalMod(folder, archive, replace);
                cancel.check();
                journal.commit(next.toJson());
                pruneLocalStore(listener);
                return true;
            } catch (PackageException | RuntimeException e) {
                try {
                    journal.undo();
                } catch (PackageException recovery) {
                    e.addSuppressed(recovery);
                }
                throw e;
            }
        }
    }

    /** Releases the content-package record before a confirmed deletion of the entire mod folder. */
    public boolean releaseLocalMod(String folder, Cancel cancel, Reporter listener) throws PackageException {
        cancel.check();
        if (!validModFolder(folder)) return false;
        try (Journal journal = Journal.lock(root, Journal.outsideRoots(layout))) {
            if (Journal.exists(root)) journal.recover(listener);
            StateFile old = load(null);
            if (old == null) return true;
            StateFile next = withoutLocalModOwner(old, folder);
            if (next == null) return false;
            if (next != old) {
                cancel.check();
                try {
                    TextFormats.writeAtomically(new File(root, StateFile.PATH), next.toJson());
                } catch (IOException e) {
                    throw Journal.io("Cannot write the state file", e);
                }
            }
            pruneLocalStore(listener);
            return true;
        }
    }

    private static boolean validModFolder(String folder) {
        return folder != null && !folder.isEmpty() && !folder.equals(".") && !folder.equals("..")
                && folder.indexOf('/') < 0 && folder.indexOf('\\') < 0 && folder.indexOf('\0') < 0;
    }

    private StateFile withoutLocalModOwner(StateFile old, String folder) throws PackageException {
        if (!SIDE.equals(old.side) || !devicePlatform.equals(old.platform)) return null;
        String prefix = Resolver.key("mods/" + folder + "/");
        StateFile.Pkg owner = null;
        for (StateFile.Pkg pkg : old.packages) {
            for (String file : pkg.files) {
                if (!Resolver.key(file).startsWith(prefix)) continue;
                if (owner != null && owner != pkg) return null;
                owner = pkg;
            }
        }
        if (owner == null) return old;
        if (!replaceableLocalMod(old, owner, folder, prefix)) return null;
        List<StateFile.Pkg> kept = new ArrayList<>(old.packages);
        kept.remove(owner);
        return old.with(kept);
    }

    private static boolean replaceableLocalMod(StateFile state, StateFile.Pkg owner, String folder, String prefix)
            throws PackageException {
        if (!owner.explicit || !owner.variant.isEmpty()
                || !owner.manifest.id.equalsIgnoreCase("levimc.internal/mcmod/" + folder)) {
            return false;
        }
        if (Source.parse(owner.ref).kind != Source.Kind.LOCAL) return false;
        Manifest.Entry entry = owner.manifest.entry(owner.variant, state.side, state.platform);
        if (entry == null || entry.modpack || !entry.deps.isEmpty() || entry.assets.size() != 1
                || entry.mcmod() == null || !entry.preInstall.isEmpty() || !entry.postInstall.isEmpty()
                || !entry.preUninstall.isEmpty() || !entry.postUninstall.isEmpty()
                || !entry.preserve.isEmpty() || !entry.purge.isEmpty()) return false;
        for (String file : owner.files) if (!Resolver.key(file).startsWith(prefix)) return false;
        for (StateFile.Pkg pkg : state.packages) {
            if (pkg == owner) continue;
            Manifest.Entry other = pkg.manifest.entry(pkg.variant, state.side, state.platform);
            if (other == null) return false;
            for (String dep : other.deps.keySet()) {
                if (Resolver.key(dep).equals(Resolver.key(owner.identity()))) return false;
            }
        }
        return true;
    }

    /** The state file, read without the lock (workspace 7.2); a tooth_lock.json is read without commits. */
    public State state() throws PackageException {
        StateFile s = load(null);
        return new State(s == null ? new StateFile(SIDE, devicePlatform, Collections.<StateFile.Pkg>emptyList()) : s);
    }

    /** Null when {@code data} is a valid {@code lip.toml}, else why not (as lip words it). */
    public static String checkPackageFile(byte[] data) {
        try {
            Manifest.parseToml(data);
            return null;
        } catch (PackageException e) {
            return e.getMessage();
        }
    }

    /** What a package archive says about itself, read without installing it. */
    public static final class PackageInfo {
        public final String id, version, name, description;
        /** Whether the archive has an entry of the default variant for (client, platform). */
        public final boolean hasEntry;
        /** Whether that entry has the fake dependency "@modpack". */
        public final boolean modpack;
        /** The dependencies of that entry ("id" or "id#variant" to range), without the fake one. */
        public final Map<String, String> deps;

        PackageInfo(Manifest m, Manifest.Entry e) {
            id = m.id;
            version = m.version;
            com.google.gson.JsonObject info = m.json.has("info") && m.json.get("info").isJsonObject() ? m.json.getAsJsonObject("info") : null;
            name = info != null && info.has("name") ? info.get("name").getAsString() : null;
            description = info != null && info.has("description") ? info.get("description").getAsString() : null;
            hasEntry = e != null;
            modpack = e != null && e.modpack;
            deps = Collections.unmodifiableMap(e == null ? Collections.<String, String>emptyMap() : new LinkedHashMap<>(e.deps));
        }
    }

    /**
     * Reads the package file of a ZIP archive or directory {@code archive} (lip.toml or tooth.json) and its entry of
     * the default variant for (client, {@code platform}); an archive that is not a package is {@code INVALID_PACKAGE}.
     */
    public static PackageInfo readPackage(File archive, String platform) throws PackageException {
        try (Archive a = Archive.local(archive)) {
            Manifest m;
            try {
                m = Manifest.read(a.read(Manifest.FILE), a.read(ToothCompat.FILE), SIDE, platform, null);
            } catch (IOException e) {
                throw new PackageException(PackageException.Kind.INVALID_PACKAGE, null, "Cannot read " + archive + ": " + e.getMessage(), e);
            }
            return new PackageInfo(m, m.entry("", SIDE, platform));
        }
    }

    /** What an operation did, or what a dry run would do. */
    public static final class Plan {
        public final List<Installed> install = new ArrayList<>(), uninstall = new ArrayList<>();
        public final List<String> markExplicit = new ArrayList<>(), unmarkExplicit = new ArrayList<>();
        /**
         * The version of the game that the host is asked to install before the transaction (the game of the workspace
         * does not satisfy a virtual dependency of the solution); null when none.
         */
        public String game;
        /** The build hint of that game ({@code bds#<hint>}), or "". */
        public String gameBuildHint = "";
        /** Whether the host is asked to uninstall the game after the transaction. */
        public boolean gameUninstall;

        public Plan() {
        }

        public boolean isEmpty() {
            return install.isEmpty() && uninstall.isEmpty() && markExplicit.isEmpty() && unmarkExplicit.isEmpty()
                    && game == null && !gameUninstall;
        }
    }

    private Plan run(Action op, List<String> args, Options options, Cancel cancel, Reporter listener) throws PackageException {
        cancel.check();
        boolean dryRun = options.dryRun;
        String proxy = config.githubProxy();
        Http http = new Http(client, config.cacheDir(), proxy != null ? proxy : defaultGithubProxy, cancel, listener);
        // A dry run takes no lock and recovers nothing (lip(1), "Dry run").
        Journal journal = dryRun ? null : Journal.lock(root, Journal.outsideRoots(layout));
        try {
            if (Journal.exists(root)) {
                if (journal != null) journal.recover(listener);
                else listener.warning("An operation on this workspace was interrupted; the dry run plans with the workspace as it is");
            }
            StateFile old = load(new Git(http));
            boolean migrated = old != null && !new File(root, StateFile.PATH).exists();
            if (old == null) old = new StateFile(SIDE, devicePlatform, Collections.<StateFile.Pkg>emptyList());
            if (!old.side.equals(SIDE)) {
                throw new PackageException(PackageException.Kind.ENV_MISMATCH, null, "The state file " + StateFile.PATH
                        + " records the side \"" + old.side + "\" in its \"side\" field, but " + Host.appName() + " manages "
                        + SIDE + " workspaces only (\"" + SIDE + "\"). Server workspaces are managed by the package manager.");
            }
            if (!dryRun) old = migrateLocalSources(old, listener);
            String game = installedGame();
            try (Resolver r = new Resolver(SIDE, old.platform, http, game)) {
                r.curseForge = curseForge;
                r.gameInstallable = gameProvider != null;
                r.noDependencies = options.noDependencies;
                for (;;) {
                    Set<String> localUpdates = new HashSet<>();
                    boolean[] gameUninstall = new boolean[1];
                    List<Resolver.Member> members = solve(op, args, old, r, localUpdates, options.noDependencies,
                            gameProvider != null, gameUninstall);
                    Map<String, StateFile.Pkg> byKey = new HashMap<>();
                    for (StateFile.Pkg p : old.packages) byKey.put(Resolver.key(p.identity()), p);
                    Set<String> kept = new HashSet<>();
                    for (Resolver.Member m : members) {
                        String key = Resolver.key(m.candidate.identity);
                        StateFile.Pkg o = byKey.get(key);
                        if (o != null && m.candidate.sameAs(o)) kept.add(key);
                    }
                    keepOverriders(old, kept);
                    Set<String> restoring = new HashSet<>();
                    List<Resolver.Member> added = new ArrayList<>();
                    Plan plan = new Plan();
                    gameChange(r.gameNeeds, plan, http, old.platform);
                    if (gameUninstall[0]) {
                        if (!r.gameNeeds.isEmpty()) {
                            Resolver.Request need = r.gameNeeds.get(0).request;
                            throw new PackageException(PackageException.Kind.UNSATISFIABLE, need.source.toString(), "Cannot uninstall"
                                    + " the game: " + (need.neededBy == null ? "it is requested" : need.neededBy + " needs it"));
                        }
                        plan.gameUninstall = true;
                    }
                    for (Resolver.Member m : members) {
                        String key = Resolver.key(m.candidate.identity);
                        StateFile.Pkg o = byKey.get(key);
                        if (!kept.contains(key)) {
                            added.add(m);
                            continue;
                        }
                        if (localUpdates.contains(key) && standaloneBedrockContent(m.candidate)) {
                            added.add(m);
                            restoring.add(key);
                        }
                        if (m.explicit && !o.explicit) plan.markExplicit.add(o.identity());
                        if (!m.explicit && o.explicit) plan.unmarkExplicit.add(o.identity());
                    }
                    List<StateFile.Pkg> removed = new ArrayList<>();
                    for (StateFile.Pkg p : old.packages) if (!kept.contains(Resolver.key(p.identity()))) removed.add(0, p);
                    if (dryRun) return dryRunPlan(old, members, added, removed, plan, listener);
                    // The packages of the catalogue are read now from the commits of their version tags; one whose
                    // package file says more than the catalogue is resolved again from its archives.
                    try {
                        for (Resolver.Member m : added) m.candidate = r.materialize(m.candidate);
                    } catch (Resolver.Distrusted d) {
                        r.distrust(d.location);
                        continue;
                    }
                    listener.info("Uninstalling " + removed.size() + ", installing " + added.size() + " packages");
                    Map<String, Set<String>> overridable = overridable(members);
                    Workspace planned = new Workspace(root, old.packages, null, false, cancel, listener, layout, config.cacheDir());
                    planned.overridable(overridable);
                    Map<String, List<String>> files = steps(planned, r, removed, added, restoring);
                    cancel.check();
                    HookAnswer hooks = confirmHooks(options.ignoreScripts, r, removed, added, byKey, confirmer, listener);
                    cancel.check();
                    if (plan.game != null) installGame(plan, cancel, listener); // before the transaction (lip-package(7))
                    if (!removed.isEmpty() || !added.isEmpty()) {
                        journal.begin();
                        StateFile next;
                        try {
                            Workspace w = new Workspace(root, old.packages, journal, !options.ignoreScripts, cancel, listener, layout, config.cacheDir());
                            w.commandRunner(commandRunner);
                            w.skipHooks(hooks.skipInstall, hooks.skipUninstall);
                            w.overridable(overridable);
                            files = steps(w, r, removed, added, restoring);
                            next = newState(old, members, byKey, files, w, plan, hooks);
                            journal.commit(next.toJson());
                        } catch (PackageException | RuntimeException e) {
                            try {
                                journal.undo();
                                // The copies of overridden files that the undone writes saved.
                                Workspace.pruneOverrides(root, old, listener);
                            } catch (PackageException u) {
                                e.addSuppressed(u);
                            }
                            throw e;
                        }
                        Workspace.pruneOverrides(root, next, listener);
                    } else {
                        try {
                            TextFormats.writeAtomically(new File(root, StateFile.PATH), newState(old, members, byKey, files, planned, plan, hooks).toJson());
                        } catch (IOException e) {
                            throw Journal.io("Cannot write the state file", e);
                        }
                    }
                    for (StateFile.Pkg p : removed) plan.uninstall.add(new Installed(p, old.side, old.platform));
                    if (migrated) new File(root, TOOTH_LOCK).delete();
                    pruneLocalStore(listener);
                    if (plan.gameUninstall) uninstallGame(cancel, listener); // after the transaction
                    return plan;
                }
            }
        } finally {
            if (journal != null) journal.close();
        }
    }

    /**
     * Deletes each file of {@code .lip/local} that the state file does not record as a source, and {@code .lip/local}
     * when it is then empty (lip-workspace(7), "Content packages"); called when an operation completes.
     */
    private void pruneLocalStore(Reporter listener) {
        File dir = LocalSources.localDir(root);
        String[] names = dir.list();
        if (names == null) return;
        Set<String> recorded = new HashSet<>();
        try {
            StateFile state = load(null);
            if (state != null) {
                for (StateFile.Pkg p : state.packages) {
                    Source s = Source.parse(p.ref);
                    if (s.kind == Source.Kind.LOCAL) recorded.add(new File(s.location).getAbsolutePath());
                }
            }
        } catch (PackageException e) {
            return;
        }
        for (String n : names) {
            File f = new File(dir, n);
            if (!recorded.contains(f.getAbsolutePath()) && !Config.delete(f)) listener.warning("Cannot delete " + f);
        }
        String[] left = dir.list();
        if (left != null && left.length == 0 && !dir.delete()) listener.warning("Cannot delete " + dir);
    }

    /** The game that the host reports for the workspace, or null (none, or no host game). */
    private String installedGame() throws PackageException {
        if (gameProvider == null) return null;
        try {
            return gameProvider.installed(root);
        } catch (IOException e) {
            throw hostFailure("Cannot read the game of the workspace", e);
        }
    }

    private void installGame(Plan plan, Cancel cancel, Reporter listener) throws PackageException {
        listener.info("Installing the game " + plan.game + (plan.gameBuildHint.isEmpty() ? "" : " (" + plan.gameBuildHint + ")"));
        try {
            gameProvider.install(root, plan.game, plan.gameBuildHint, listener, cancel);
        } catch (IOException e) {
            cancel.check();
            throw hostFailure("Cannot install the game " + plan.game, e);
        }
        cancel.check();
    }

    /**
     * Asks the host to uninstall the game, after the transaction; a failure is reported as an error, as the packages
     * have changed already and the plan says how.
     */
    private void uninstallGame(Cancel cancel, Reporter listener) {
        listener.info("Uninstalling the game");
        try {
            gameProvider.uninstall(root, listener, cancel);
        } catch (IOException e) {
            listener.error("Cannot uninstall the game: " + e.getMessage());
        }
    }

    /** A failure of the host: cancelled ({@code InterruptedIOException}) as the token says, else IO. */
    private static PackageException hostFailure(String what, IOException e) {
        if (e.getCause() instanceof PackageException) return (PackageException) e.getCause();
        return new PackageException(PackageException.Kind.IO, null, what + ": " + e.getMessage(), e);
    }

    /**
     * Sets the game of {@code plan} from the requests of the game of the solution: when the game of the workspace does
     * not satisfy one of them, the host installs a game that satisfies all of them: the version they name exactly, else
     * the newest release of the versions of the client of the platform that levimc.org lists (lip-catalog(7),
     * "Versions of the client").
     */
    private static void gameChange(List<Resolver.GameNeed> needs, Plan plan, Http http, String platform) throws PackageException {
        boolean change = false;
        for (Resolver.GameNeed n : needs) change |= !n.satisfied;
        if (!change) return;
        List<String> ranges = new ArrayList<>();
        String hint = "", exact = null;
        for (Resolver.GameNeed n : needs) {
            Source s = n.request.source;
            String range = n.request.range != null ? n.request.range.trim() : s.version != null ? s.version.toString() : null;
            if (range != null && !ranges.contains(range)) ranges.add(range);
            if (range != null && exact == null && SemVer.parse(range) != null) exact = range;
            String h = Virtual.buildHint(s);
            if (!h.isEmpty() && !hint.isEmpty() && !h.equals(hint)) {
                throw new PackageException(PackageException.Kind.UNSATISFIABLE, s.toString(), "The dependencies on the game"
                        + " ask for the builds " + hint + " and " + h);
            }
            if (!h.isEmpty()) hint = h;
        }
        List<String> offered = new ArrayList<>();
        if (exact != null) {
            offered.add(exact);
        } else {
            String url = org.levimc.lip.catalog.ClientVersions.url(platform);
            byte[] list = url == null ? null : http.getOrNull(url);
            if (list != null) {
                for (org.levimc.lip.catalog.ClientVersions.Version v : org.levimc.lip.catalog.ClientVersions.releases(
                        org.levimc.lip.catalog.ClientVersions.read(platform, new String(list, StandardCharsets.UTF_8)))) {
                    String version = Virtual.version(v.version);
                    if (version != null && !offered.contains(version)) offered.add(version);
                }
            }
        }
        String best = null;
        for (String v : offered) {
            boolean all = true;
            for (String r : ranges) all &= Virtual.satisfies(v, r);
            if (all && (best == null || SemVer.parse(v).compareTo(SemVer.parse(best)) > 0)) best = v;
        }
        if (best == null) {
            throw new PackageException(PackageException.Kind.GAME_VERSION_UNSUPPORTED, null, "No version of the game"
                    + (exact == null ? " that levimc.org lists for " + platform : "") + " satisfies " + String.join(", ", ranges));
        }
        plan.game = best;
        plan.gameBuildHint = hint;
    }

    /** The plan of a dry run: the packages it would install (without files) and uninstall, and the messages naming them. */
    private static Plan dryRunPlan(StateFile old, List<Resolver.Member> members, List<Resolver.Member> added,
                                   List<StateFile.Pkg> removed, Plan plan, Reporter listener) {
        for (StateFile.Pkg p : removed) {
            plan.uninstall.add(new Installed(p, old.side, old.platform));
            listener.info("Would uninstall " + p.identity() + " " + p.manifest.version);
        }
        if (plan.game != null) listener.info("Would install the game " + plan.game);
        for (Resolver.Member m : members) {
            if (!added.contains(m)) continue;
            Resolver.Candidate c = m.candidate;
            StateFile.Pkg p = new StateFile.Pkg(c.manifest, c.source.variant, m.explicit, c.source.toString(), c.commit,
                    Collections.<String>emptyList());
            plan.install.add(new Installed(p, old.side, old.platform));
            listener.info("Would install " + c.identity + " " + c.version());
        }
        for (String i : plan.markExplicit) listener.info("Would mark " + i + " explicitly installed");
        for (String i : plan.unmarkExplicit) listener.info("Would mark " + i + " installed as a dependency");
        if (plan.gameUninstall) listener.info("Would uninstall the game");
        return plan;
    }

    /**
     * The state with the local sources of the legacy local store of a data directory ({@code <data>/local/<12 hex>/})
     * moved to the local store of the workspace ({@link LocalSources}); a source that cannot be moved is kept.
     */
    private StateFile migrateLocalSources(StateFile old, Reporter listener) {
        List<StateFile.Pkg> pkgs = new ArrayList<>();
        boolean changed = false;
        for (StateFile.Pkg p : old.packages) {
            StateFile.Pkg q = p;
            try {
                Source s = Source.parse(p.ref);
                if (s.kind == Source.Kind.LOCAL) {
                    File moved = LocalSources.migrate(root, new File(s.location));
                    if (!moved.getPath().equals(s.location)) {
                        String ref = Source.fileUri(moved.getAbsolutePath()) + (s.variant.isEmpty() ? "" : "#" + s.variant);
                        q = p.kept(p.explicit, ref);
                        changed = true;
                    }
                }
            } catch (PackageException | IOException | RuntimeException e) {
                listener.warning("Cannot move the local source of " + p.identity() + " to the workspace: " + e.getMessage());
            }
            pkgs.add(q);
        }
        return changed ? old.with(pkgs) : old;
    }

    /**
     * Leaves out of {@code kept} (lowercase identities) each package that overrides a file of an installed package
     * that the operation replaces or uninstalls: it is uninstalled before that package and installed again after it,
     * so that it overrides the files of the new one (lip-workspace(7), "Installing and uninstalling").
     */
    private static void keepOverriders(StateFile old, Set<String> kept) {
        Set<String> installed = new HashSet<>();
        for (StateFile.Pkg p : old.packages) installed.add(Resolver.key(p.identity()));
        for (boolean changed = true; changed; ) {
            changed = false;
            for (StateFile.Pkg p : old.packages) {
                String key = Resolver.key(p.identity());
                if (!kept.contains(key)) continue;
                for (StateFile.Override o : p.overrides()) {
                    String owner = Resolver.key(o.owner);
                    if (installed.contains(owner) && !kept.contains(owner)) {
                        kept.remove(key);
                        changed = true;
                        break;
                    }
                }
            }
        }
    }

    /**
     * For each package of the solution, by lowercase identity, the packages of the solution whose files it may
     * override: those that it depends on, directly or through other packages of the solution, and that do not depend
     * on it (lip-workspace(7), "Installing and uninstalling").
     */
    static Map<String, Set<String>> overridable(List<Resolver.Member> members) {
        Map<String, List<String>> deps = Resolver.dependencies(members);
        Map<String, Set<String>> reach = new HashMap<>();
        for (String start : deps.keySet()) {
            Set<String> seen = new HashSet<>();
            List<String> stack = new ArrayList<>(deps.get(start));
            while (!stack.isEmpty()) {
                String d = stack.remove(stack.size() - 1);
                if (seen.add(d)) stack.addAll(deps.getOrDefault(d, Collections.<String>emptyList()));
            }
            reach.put(start, seen);
        }
        Map<String, Set<String>> out = new HashMap<>();
        for (Map.Entry<String, Set<String>> p : reach.entrySet()) {
            Set<String> may = new HashSet<>();
            for (String o : p.getValue()) {
                if (!o.equals(p.getKey()) && !reach.getOrDefault(o, Collections.<String>emptySet()).contains(p.getKey())) may.add(o);
            }
            out.put(p.getKey(), may);
        }
        return out;
    }

    private static boolean standaloneBedrockContent(Resolver.Candidate c) {
        Manifest.Entry entry = c.entry;
        if (c.source.kind != Source.Kind.LOCAL || entry.modpack || !entry.deps.isEmpty() || entry.assets.size() != 1
                || Hooks.hasCommands(entry)) return false;
        Manifest.Asset asset = entry.assets.get(0);
        return asset.bedrock() && ("content." + asset.type).equals(asset.src)
                && Resolver.key(c.manifest.id).startsWith(Resolver.INTERNAL + asset.type + "/");
    }

    /** The steps of an operation (design 1.5): uninstalls in reverse installation order, then installs in order. */
    private static Map<String, List<String>> steps(Workspace w, Resolver r, List<StateFile.Pkg> removed,
                                                   List<Resolver.Member> added, Set<String> restoring) throws PackageException {
        if (!removed.isEmpty() || !added.isEmpty()) w.prepareMods(); // only an operation that changes the workspace (workspace 2)
        for (StateFile.Pkg p : removed) w.uninstall(p, r.installed(p).entry);
        Map<String, List<String>> files = new HashMap<>();
        for (Resolver.Member m : added) {
            String key = Resolver.key(m.candidate.identity);
            files.put(key, w.install(r, m.candidate, restoring.contains(key)));
        }
        for (StateFile.Pkg p : removed) w.removeDisabledManifests(p, r.installed(p).entry);
        w.activatePacks();
        return files;
    }

    /** The packages whose hook commands the user did not let run, by key (lip-workspace(7), "Confirming hook commands"). */
    private static final class HookAnswer {
        /** Whether the operation may run hooks (it does not ignore scripts). */
        final boolean mayRun;
        final Set<String> skipInstall = new HashSet<>(), skipUninstall = new HashSet<>();

        HookAnswer(boolean mayRun) {
            this.mayRun = mayRun;
        }
    }

    /**
     * Asks the confirmer, once, whether to run the hook commands of the packages that need a confirmation: those the
     * operation installs whose hooks have a command, and those it uninstalls that would run an uninstall hook command,
     * unless the state file records their hooks hash as confirmed for the package of the same identity.
     */
    private static HookAnswer confirmHooks(boolean ignoreScripts, Resolver r, List<StateFile.Pkg> removed,
                                           List<Resolver.Member> added, Map<String, StateFile.Pkg> byKey,
                                           Confirmer confirmer, Reporter listener) throws PackageException {
        HookAnswer a = new HookAnswer(!ignoreScripts);
        if (ignoreScripts) return a;
        List<HookConfirmation> asks = new ArrayList<>();
        Set<String> install = new HashSet<>(), uninstall = new HashSet<>();
        for (StateFile.Pkg p : removed) {
            Manifest.Entry e = r.installed(p).entry;
            if (Hooks.hasUninstallCommands(e) && !Hooks.hash(e).equals(p.hooksConfirmed)) {
                asks.add(Hooks.confirmation(p.identity(), p.manifest.version, true, e));
                uninstall.add(Resolver.key(p.identity()));
            }
        }
        for (Resolver.Member m : added) {
            Manifest.Entry e = m.candidate.entry;
            String key = Resolver.key(m.candidate.identity);
            StateFile.Pkg o = byKey.get(key);
            if (Hooks.hasCommands(e) && (o == null || !Hooks.hash(e).equals(o.hooksConfirmed))) {
                asks.add(Hooks.confirmation(m.candidate.identity, m.candidate.version(), false, e));
                install.add(key);
            }
        }
        if (asks.isEmpty()) return a;
        StringBuilder text = new StringBuilder("These packages have hook commands that need your confirmation:");
        for (HookConfirmation q : asks) {
            text.append("\n  ").append(q.identity).append(q.uninstall ? " (uninstalling)" : "");
            for (String c : q.commands) text.append("\n    ").append(c);
        }
        listener.info(text.toString());
        if (confirmer.confirmHooks(Collections.unmodifiableList(asks))) {
            listener.info("Running the hook commands");
        } else {
            listener.warning("Skipping the hook commands that were not confirmed");
            a.skipInstall.addAll(install);
            a.skipUninstall.addAll(uninstall);
        }
        return a;
    }

    private static StateFile newState(StateFile old, List<Resolver.Member> members, Map<String, StateFile.Pkg> byKey,
                                      Map<String, List<String>> files, Workspace w, Plan plan, HookAnswer hooks)
            throws PackageException {
        List<StateFile.Pkg> pkgs = new ArrayList<>();
        for (Resolver.Member m : members) {
            Resolver.Candidate c = m.candidate;
            String key = Resolver.key(c.identity);
            List<String> f = files.get(key);
            StateFile.Pkg o = byKey.get(key);
            String recorded = o == null ? null : o.hooksConfirmed;
            // An installed package records its hooks hash when its commands could run; every other keeps what was recorded.
            String confirmed = f != null && Hooks.hasCommands(c.entry) && hooks.mayRun && !hooks.skipInstall.contains(key)
                    ? Hooks.hash(c.entry) : recorded;
            // A package the operation keeps installed keeps what was recorded of it (its overrides included); one that
            // it installs records the files of other packages that it overrode.
            StateFile.Pkg p = f == null ? o.kept(m.explicit, c.source.toString())
                    : new StateFile.Pkg(c.manifest, c.source.variant, m.explicit, c.source.toString(), c.commit, f, confirmed,
                    w.overridesOf(key));
            pkgs.add(p);
            if (f != null) plan.install.add(new Installed(p, old.side, old.platform));
        }
        return old.with(pkgs);
    }

    /**
     * The packages that satisfy the requests of the operation (cli 5.1-5.3), in installation order. An argument
     * names the installed package of its identity (for a URL or local path: of its first candidate). An argument that
     * names the game (minecraft, or its alias bds) is a request of the game, which the host installs or uninstalls
     * ({@code gameUninstall}); without a host game it is no package.
     */
    private static List<Resolver.Member> solve(Action op, List<String> args, StateFile old, Resolver r,
                                               Set<String> localUpdates, boolean noDependencies, boolean hostGame,
                                               boolean[] gameUninstall) throws PackageException {
        List<Resolver.Request> requests = new ArrayList<>();
        Set<String> targets = new HashSet<>();
        for (String a : args) {
            Source game = virtualArgument(a);
            if (game != null) {
                if (!hostGame) {
                    throw new PackageException(PackageException.Kind.NO_PACKAGE_FOUND, a, a + " is the game, which the"
                            + " host sets up for the workspace; it is no package");
                }
                String why = Virtual.checkVariant(game.location, game.variant);
                if (why != null) throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, a, why);
                if (op == Action.UNINSTALL) gameUninstall[0] = true;
                else requests.add(new Resolver.Request(game, null, true, false, true, null));
                continue;
            }
            Source s = op == Action.UNINSTALL ? null : Source.parse(a);
            String identity = s == null ? a : s.kind == Source.Kind.REPO ? s.identity(s.location) : first(r.resolve(s, null, op == Action.UPDATE));
            StateFile.Pkg p = find(old, identity);
            if (p == null && op != Action.INSTALL) throw new PackageException(PackageException.Kind.NOT_INSTALLED, a, a + " is not installed");
            if (op == Action.UNINSTALL && !p.explicit && !noDependencies) {
                throw new PackageException(PackageException.Kind.NOT_EXPLICIT, a, a + " is not explicitly installed");
            }
            if (op == Action.INSTALL && p != null && p.explicit) {
                throw new PackageException(PackageException.Kind.ALREADY_EXPLICITLY_INSTALLED, a, p.identity() + " is already explicitly installed");
            }
            String key = Resolver.key(identity);
            if (!targets.add(key) && s != null) {
                throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, a, "Two package arguments request " + identity);
            }
            if (op == Action.UPDATE && s.kind == Source.Kind.LOCAL) localUpdates.add(key);
            if (s != null) requests.add(new Resolver.Request(s, null, true, op == Action.UPDATE, op == Action.INSTALL, null));
        }
        for (StateFile.Pkg p : old.packages) {
            // Without dependencies, every installed package is kept as it is, explicit or not.
            if (!p.explicit && !noDependencies || targets.contains(Resolver.key(p.identity()))) continue;
            Source s = Source.parse(p.ref);
            boolean update = op == Action.UPDATE && args.isEmpty() && p.explicit
                    && (s.kind != Source.Kind.LOCAL || new File(s.location).exists());
            Resolver.Request request = new Resolver.Request(s, null, p.explicit, update, !update, null);
            request.replaceable = op == Action.INSTALL && Resolver.key(p.manifest.id).startsWith(Resolver.INTERNAL);
            requests.add(request);
        }
        List<Resolver.Candidate> installed = new ArrayList<>();
        for (StateFile.Pkg p : old.packages) installed.add(r.installed(p));
        return r.solve(requests, installed);
    }

    /** The source of an argument that names the game (minecraft or bds, short or not, any ref), else null. */
    private static Source virtualArgument(String a) {
        try {
            Source s = Source.parse(Source.expandBare(a));
            return Virtual.is(s) ? s : null;
        } catch (PackageException e) {
            return null;
        }
    }

    private static String first(Resolver.Candidates cs) throws PackageException {
        Resolver.Candidate c = cs.get(0);
        if (c == null) throw cs.none();
        return c.identity;
    }

    private static StateFile.Pkg find(StateFile s, String identity) {
        for (StateFile.Pkg p : s.packages) if (Resolver.key(p.identity()).equals(Resolver.key(identity))) return p;
        return null;
    }

    /**
     * The state file; without one, the state compatibility 3 derives from a tooth_lock.json (commits through
     * {@code git}, none when null); null when neither exists.
     */
    private StateFile load(Git git) throws PackageException {
        File state = new File(root, StateFile.PATH), lock = new File(root, TOOTH_LOCK);
        try {
            if (state.exists()) return StateFile.parse(Files.readAllBytes(state.toPath()));
            return lock.isFile() ? migrate(Files.readAllBytes(lock.toPath()), git) : null;
        } catch (IOException e) {
            throw Journal.io("Cannot read the state of the workspace", e);
        }
    }

    /** compatibility 3: the state file of a tooth_lock.json for (client, device platform); null when it is not one. */
    private StateFile migrate(byte[] data, Git git) throws PackageException {
        List<JsonObject> members = new ArrayList<>();
        try {
            JsonObject o = TextFormats.parseJson(data).getAsJsonObject();
            if (!Manifest.isNumber(o.get("format_version"), 3) || Manifest.array(o, "packages") == null) return null;
            for (JsonElement e : Manifest.array(o, "packages")) {
                JsonObject m = e.getAsJsonObject(); // members of other types throw: not a tooth_lock.json of compat 3
                Manifest.string(m, "variant", true);
                if (Manifest.object(m, "manifest") == null || Manifest.strings(m, "files") == null
                        || !m.get("locked").getAsJsonPrimitive().isBoolean()) return null;
                members.add(m);
            }
        } catch (RuntimeException e) {
            return null;
        }
        Map<String, StateFile.Pkg> pkgs = new LinkedHashMap<>();
        Map<String, List<String>> edges = new HashMap<>();
        Map<String, List<Git.Ref>> refs = new HashMap<>();
        for (JsonObject m : members) {
            Manifest manifest;
            String variant = m.get("variant").getAsString();
            try {
                manifest = Manifest.read(null, m.get("manifest").toString().getBytes(StandardCharsets.UTF_8), SIDE, devicePlatform, null);
            } catch (PackageException e) {
                continue;
            }
            Manifest.Entry entry = manifest.entry(variant, SIDE, devicePlatform);
            if (entry == null) continue;
            String ref = variant.isEmpty() ? manifest.id : manifest.id + "#" + variant, commit = null;
            if (git != null) {
                // The tag of the version alone: a repository is never listed to learn its versions here.
                String tag = "refs/tags/v" + manifest.version, k = Resolver.key(manifest.id) + "\n" + tag;
                if (!refs.containsKey(k)) refs.put(k, git.lsRefs(manifest.id, Collections.singletonList(tag)));
                for (Git.Ref t : refs.get(k)) if (t.name.equals(tag)) commit = t.commit;
                if (commit == null) {
                    throw new PackageException(PackageException.Kind.NO_PACKAGE_FOUND, ref,
                            "The tag v" + manifest.version + " of " + manifest.id + " (from " + TOOTH_LOCK + ") is not found");
                }
            }
            List<String> files = new ArrayList<>();
            Path base = root.getAbsoluteFile().toPath().normalize();
            for (String f : Manifest.strings(m, "files")) {
                Path p = (new File(f).isAbsolute() ? new File(f).toPath() : base.resolve(f)).normalize();
                if (p.startsWith(base) && !p.equals(base)) files.add(base.relativize(p).toString().replace(File.separatorChar, '/'));
            }
            StateFile.Pkg pkg = new StateFile.Pkg(manifest, variant, m.get("locked").getAsBoolean(), ref, commit, files);
            pkgs.put(Resolver.key(pkg.identity()), pkg);
            edges.put(Resolver.key(pkg.identity()), new ArrayList<>(entry.deps.keySet()));
        }
        for (List<String> to : edges.values()) {
            to.replaceAll(Resolver::key);
            to.retainAll(pkgs.keySet());
        }
        List<StateFile.Pkg> ordered = new ArrayList<>();
        for (String id : Resolver.order(new ArrayList<>(pkgs.keySet()), edges)) ordered.add(pkgs.get(id));
        return new StateFile(SIDE, devicePlatform, ordered);
    }

    /** The state of a workspace (workspace 7.1). */
    public static final class State {
        public final String side, platform;
        /** In installation order. */
        public final List<Installed> packages;

        State(StateFile s) {
            side = s.side;
            platform = s.platform;
            List<Installed> list = new ArrayList<>();
            for (StateFile.Pkg p : s.packages) list.add(new Installed(p, s.side, s.platform));
            packages = Collections.unmodifiableList(list);
        }

        /**
         * Reads the content of a state file ({@code .lip/state.json}, state.json(5)) without a workspace; an invalid
         * one is {@code INVALID_WORKSPACE}.
         */
        public static State parse(byte[] stateJson) throws PackageException {
            return new State(StateFile.parse(stateJson));
        }
    }

    /** One installed package. */
    public static final class Installed {
        public final String identity, id, variant, version, source, commit;
        public final boolean explicit;
        /** Whether its source is a remote repository (a GitHub id, curseforge.com/*, LeviLamina), not a file or URL. */
        public final boolean remote;
        public final List<String> files;
        public final JsonObject manifest;
        private final Map<String, String> deps;

        Installed(StateFile.Pkg p, String side, String platform) {
            identity = p.identity();
            id = p.manifest.id;
            variant = p.variant;
            version = p.manifest.version;
            source = p.ref;
            commit = p.commit;
            explicit = p.explicit;
            boolean repo;
            try {
                repo = Source.parse(p.ref).kind == Source.Kind.REPO;
            } catch (PackageException e) {
                repo = false;
            }
            remote = repo;
            files = p.files;
            manifest = p.manifest.json;
            Manifest.Entry e = p.manifest.entry(p.variant, side, platform);
            deps = Collections.unmodifiableMap(e == null ? Collections.<String, String>emptyMap() : e.deps);
        }

        /** The dependencies of its entry ("id" or "id#variant" to range). */
        public Map<String, String> deps() {
            return deps;
        }

        /** The mod name, from the {@code mods/<name>/manifest.json} it owns; or null. */
        public String modName() {
            return Resolver.modName(files);
        }
    }
}
