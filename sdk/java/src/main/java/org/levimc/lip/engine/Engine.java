package org.levimc.lip.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.config.Config;
import org.levimc.lip.config.Scope;
import org.levimc.lip.config.Setting;
import org.levimc.lip.host.AdoptedContent;
import org.levimc.lip.host.ArchiveReader;
import org.levimc.lip.host.AssetHandler;
import org.levimc.lip.host.AssetPlanResult;
import org.levimc.lip.host.CommandRunner;
import org.levimc.lip.host.Confirmer;
import org.levimc.lip.host.GameProvider;
import org.levimc.lip.host.HookConfirmation;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.PackageAssetState;
import org.levimc.lip.host.ProgressStage;
import org.levimc.lip.host.ProgressUnit;
import org.levimc.lip.host.ProvidedPackage;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.host.SourceProvider;
import org.levimc.lip.host.UnownedScanRequest;
import org.levimc.lip.internal.ClientVersionsCore;
import org.levimc.lip.internal.GithubProxyCore;
import org.levimc.lip.internal.HostInternals;
import org.levimc.lip.internal.RegionCore;
import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.VersionsInternal;
import org.levimc.lip.internal.content.LocalSources;
import org.levimc.lip.internal.toml.TextFormats;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.io.Closeable;
import java.io.File;
import java.io.FileInputStream;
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
import java.util.Locale;
import java.util.Map;
import java.util.Set;

import okhttp3.OkHttpClient;

/**
 * Workspace operations of either side on one workspace (protocol/lip-sdk.3.scd, "engine"; protocol/lip-workspace.7.scd).
 */
public final class Engine implements Closeable {
    static final String SIDE = Manifest.SIDE_CLIENT;
    static final String TOOTH_LOCK = "tooth_lock.json";

    enum Action { INSTALL, UPDATE, UNINSTALL }

    private final File root;
    private final Cache cache;
    private final OkHttpClient client;
    private final String devicePlatform, githubProxy;
    private final Host host;
    private List<String> protectedDirs;
    private String side = SIDE;
    private boolean legacyRoleVariants;
    private GameProvider gameProvider;
    private CommandRunner commandRunner;
    private AssetHandler assetHandler;
    private SourceProvider sourceProvider;
    private Confirmer confirmer = Confirmer.UNATTENDED;
    private volatile Reporter reporter = HostInternals.NOOP_REPORTER;

    Engine(File workspace, Cache cache, OkHttpClient client, String devicePlatform, String githubProxy) {
        this(workspace, cache, client, devicePlatform, githubProxy, Collections.<String>emptyList(), null);
    }

    Engine(File workspace, Cache cache, OkHttpClient client, String devicePlatform, String githubProxy,
           List<String> protectedDirs, Host host) {
        this.root = workspace;
        this.cache = cache;
        this.client = client;
        this.devicePlatform = devicePlatform;
        this.githubProxy = githubProxy;
        this.protectedDirs = protectedDirs == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(protectedDirs));
        this.host = host;
    }

    @Override
    public void close() {
    }

    File workspaceRoot() { return root; }
    String devicePlatform() { return devicePlatform; }
    List<String> protectedDirs() { return protectedDirs; }
    boolean isLegacyRoleVariants() { return legacyRoleVariants; }
    GameProvider gameProvider() { return gameProvider; }
    CommandRunner commandRunner() { return commandRunner; }
    AssetHandler assetHandler() { return assetHandler; }
    SourceProvider sourceProvider() { return sourceProvider; }
    Confirmer currentConfirmer() { return confirmer; }
    Reporter currentReporter() { return reporter; }

    Engine side(String side) {
        checkSide(side);
        this.side = side;
        return this;
    }

    static void checkSide(String side) {
        if (!Manifest.SIDE_CLIENT.equals(side) && !Manifest.SIDE_SERVER.equals(side)) {
            throw new IllegalArgumentException("the side is \"server\" or \"client\", not \"" + side + "\"");
        }
    }

    String side() {
        return side;
    }

    Engine legacyRoleVariants(boolean on) {
        this.legacyRoleVariants = on;
        return this;
    }

    Engine protectedDirs(List<String> dirs) {
        this.protectedDirs = dirs == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(dirs));
        return this;
    }

    Engine gameProvider(GameProvider provider) {
        this.gameProvider = provider;
        return this;
    }

    Engine commandRunner(CommandRunner runner) {
        this.commandRunner = runner;
        return this;
    }

    Engine assetHandler(AssetHandler handler) {
        this.assetHandler = handler;
        return this;
    }

    Engine sourceProvider(SourceProvider provider) {
        this.sourceProvider = provider;
        return this;
    }

    Engine confirmer(Confirmer confirmer) {
        this.confirmer = confirmer == null ? Confirmer.UNATTENDED : confirmer;
        return this;
    }

    Engine reporter(Reporter reporter) {
        this.reporter = reporter == null ? HostInternals.NOOP_REPORTER : reporter;
        return this;
    }

    static String githubProxied(String proxy, String url) {
        return Http.proxied(proxy, url);
    }

    static boolean hasJournal(File workspace) {
        return Journal.exists(workspace);
    }

    public boolean hasJournal(Cancel cancel) throws LipException {
        PackageException.checkCancel(cancel);
        return Journal.exists(root);
    }

    Plan plan(Action action, List<String> args, OperationOptions options, Cancel cancel) throws LipException {
        Reporter reporter = this.reporter;
        OperationOptions o = new OperationOptions(true, options.ignoreScripts(), options.noDependencies());
        return run(action, args, o, cancel, reporter, true);
    }

    public List<PlannedPackage> plan(List<String> requests, boolean update, Cancel cancel) throws LipException {
        return plan(update ? Action.UPDATE : Action.INSTALL, requests, new OperationOptions(false, false, false), cancel).packages;
    }

    public void install(List<String> requests, OperationOptions options, Cancel cancel) throws LipException {
        installWithPlan(requests, options, cancel);
    }

    Plan installWithPlan(List<String> sources, OperationOptions options, Cancel cancel) throws LipException {
        Reporter reporter = this.reporter;
        return run(Action.INSTALL, sources, options == null ? new OperationOptions(false, false, false) : options, cancel, reporter, false);
    }

    public void update(List<String> requests, OperationOptions options, Cancel cancel) throws LipException {
        updateWithPlan(requests, options, cancel);
    }

    Plan updateWithPlan(List<String> sources, OperationOptions options, Cancel cancel) throws LipException {
        Reporter reporter = this.reporter;
        return run(Action.UPDATE, sources, options == null ? new OperationOptions(false, false, false) : options, cancel, reporter, false);
    }

    public void uninstall(List<String> requests, OperationOptions options, Cancel cancel) throws LipException {
        uninstallWithPlan(requests, options, cancel);
    }

    Plan uninstallWithPlan(List<String> identities, OperationOptions options, Cancel cancel) throws LipException {
        Reporter reporter = this.reporter;
        return run(Action.UNINSTALL, identities, options == null ? new OperationOptions(false, false, false) : options, cancel, reporter, false);
    }

    public SetupPlan planSetup(SetupRequest request, Cancel cancel) throws LipException {
        return SetupRunner.run(this, request, new OperationOptions(true, false, false), cancel, true);
    }

    public void setup(SetupRequest request, OperationOptions options, Cancel cancel) throws LipException {
        SetupRunner.run(this, request, options, cancel, false);
    }

    public InstalledList list(Cancel cancel) throws LipException {
        PackageException.checkCancel(cancel);
        List<String> explicit = new ArrayList<>(), implicit = new ArrayList<>();
        for (InstalledPackage p : state().packages) {
            (p.explicit() ? explicit : implicit).add(p.identity() + "@" + p.version());
        }
        return new InstalledList(explicit, implicit);
    }

    public void cacheClean(Cancel cancel) throws LipException {
        Reporter reporter = this.reporter;
        PackageException.checkCancel(cancel);
        Http.progress(reporter, "cache_clean", ProgressStage.CACHE_CLEAN, "", ProgressUnit.FILES, 0, 0, false);
        cache.clean();
        Http.progress(reporter, "cache_clean", ProgressStage.CACHE_CLEAN, "", ProgressUnit.FILES, 1, 1, true);
    }

    public long cacheSize(Cancel cancel) throws LipException {
        PackageException.checkCancel(cancel);
        return cache.size();
    }

    public void recover(Cancel cancel) throws LipException {
        recoverWithResult(cancel);
    }

    boolean recoverWithResult(Cancel cancel) throws PackageException {
        Reporter listener = this.reporter;
        PackageException.checkCancel(cancel);
        try (Journal j = Journal.lock(root)) {
            if (!Journal.exists(root)) return false;
            j.recover(listener);
            return true;
        }
    }

    /**
     * Adoption (lip-workspace(7), "Adoption"; lip-sdk(3), {@code Engine.adopt}): delegates unowned content discovery
     * purely to {@link AssetHandler#scanUnowned}, stores each archive in {@code .lip/local} and records it in
     * {@code state.json}; returns the adopted identities (empty when {@link AssetHandler} is absent).
     */
    public List<String> adopt(Cancel cancel) throws LipException {
        Reporter listener = this.reporter;
        PackageException.checkCancel(cancel);
        if (assetHandler == null) return Collections.emptyList();
        List<String> adopted = new ArrayList<>();
        try (Journal journal = Journal.lock(root)) {
            if (Journal.exists(root)) journal.recover(listener);
            File stateFile = new File(root, StateFile.PATH);
            if (!stateFile.exists() && new File(root, TOOTH_LOCK).exists()) return adopted;
            StateFile old = load(null);
            if (old == null) old = new StateFile(side, devicePlatform, Collections.<StateFile.Pkg>emptyList());
            if (!old.side.equals(side)) return adopted;

            List<PackageAssetState> installedStates = new ArrayList<>();
            for (StateFile.Pkg p : old.packages) {
                Manifest.Entry e = p.manifest.entry(p.variant, old.side, old.platform);
                installedStates.add(new PackageAssetState(p.identity(), p.files,
                        e == null ? Collections.<String>emptyList() : e.assetTypes(), p.assetData));
            }
            List<AdoptedContent> items;
            try {
                items = assetHandler.scanUnowned(new UnownedScanRequest(root, old.side, old.platform, installedStates), cancel);
            } catch (LipException e) {
                throw PackageException.fromHost("AssetHandler.scanUnowned failed", e);
            }
            if (items == null || items.isEmpty()) return adopted;

            Set<String> owned = new HashSet<>(), identities = new HashSet<>();
            for (StateFile.Pkg p : old.packages) {
                identities.add(Resolver.key(p.identity()));
                for (String f : p.files) owned.add(Resolver.key(f));
            }
            List<StateFile.Pkg> pkgs = new ArrayList<>(old.packages);
            for (AdoptedContent item : items) {
                if (item == null) continue;
                PackageException.checkCancel(cancel);
                Manifest m;
                try {
                    m = Manifest.parseToml(item.manifest());
                } catch (PackageException e) {
                    listener.warning("Not adopting " + item.id() + ": " + e.getMessage());
                    continue;
                }
                boolean free = m.entry("", old.side, old.platform) != null
                        && !identities.contains(Resolver.key(m.id));
                for (String f : item.files()) free &= journal.safe(f) && !owned.contains(Resolver.key(f));
                if (!free) continue;

                File stored;
                try {
                    stored = storeAdoptedContent(item);
                } catch (IOException e) {
                    listener.warning("Not adopting " + m.id + ": " + e.getMessage());
                    continue;
                }
                String ref = Source.fileUri(stored.getAbsolutePath());
                pkgs.add(new StateFile.Pkg(m, "", true, ref, null, item.files(), item.assetData(), null, null));
                identities.add(Resolver.key(m.id));
                for (String f : item.files()) owned.add(Resolver.key(f));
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

    private File storeAdoptedContent(AdoptedContent item) throws IOException {
        Map<String, byte[]> entries = new LinkedHashMap<>();
        entries.put(Manifest.FILE, item.manifest());
        File contentPath = item.contentPath();
        String contentFileName = item.contentFileName();
        if (contentPath != null && contentFileName != null && !contentFileName.isEmpty()) {
            byte[] contentBytes = contentPath.isDirectory()
                    ? LocalSources.zipDirectoryToBytes(contentPath)
                    : Files.readAllBytes(contentPath.toPath());
            entries.put(contentFileName, contentBytes);
        }
        return LocalSources.importEntries(root, entries);
    }

    /**
     * Detaches the state record of a locally-sourced content package owning files under {@code pathPrefix}
     * without touching any workspace file outside {@code .lip} (protocol/lip-sdk.3.scd, "Local package ownership").
     */
    public boolean releaseLocalOwner(String pathPrefix, Cancel cancel) throws LipException {
        Reporter listener = this.reporter;
        PackageException.checkCancel(cancel);
        String prefix = normalizePathPrefix(pathPrefix);
        if (prefix == null) return false;
        try (Journal journal = Journal.lock(root)) {
            if (Journal.exists(root)) journal.recover(listener);
            StateFile old = load(null);
            if (old == null) return true;
            StateFile next = withoutLocalOwner(old, prefix);
            if (next == null) return false;
            if (next != old) {
                PackageException.checkCancel(cancel);
                try {
                    TextFormats.writeAtomically(new File(root, StateFile.PATH), next.toJson());
                } catch (IOException e) {
                    throw Journal.io("Cannot write the state file", e);
                }
                pruneLocalStore(listener);
            }
            return true;
        }
    }

    private static String normalizePathPrefix(String pathPrefix) {
        if (pathPrefix == null || pathPrefix.isEmpty()) return null;
        if (pathPrefix.startsWith("/") || pathPrefix.indexOf('\\') >= 0 || pathPrefix.indexOf('\0') >= 0) return null;
        if (pathPrefix.length() >= 2 && pathPrefix.charAt(1) == ':'
                && ((pathPrefix.charAt(0) >= 'A' && pathPrefix.charAt(0) <= 'Z')
                || (pathPrefix.charAt(0) >= 'a' && pathPrefix.charAt(0) <= 'z'))) {
            return null;
        }
        if (("/" + pathPrefix + "/").contains("/../") || pathPrefix.contains("//")) return null;
        String trimmed = pathPrefix;
        while (trimmed.endsWith("/")) trimmed = trimmed.substring(0, trimmed.length() - 1);
        if (trimmed.isEmpty() || trimmed.equals(".")) return null;
        for (String seg : trimmed.split("/", -1)) {
            if (seg.isEmpty() || seg.equals(".") || seg.equals("..")) return null;
        }
        String first = trimmed.indexOf('/') < 0 ? trimmed : trimmed.substring(0, trimmed.indexOf('/'));
        if (Resolver.key(first).equals(Journal.DIR)) return null;
        return trimmed + "/";
    }

    private static boolean pathUnderPrefix(String file, String prefix, String platform) {
        if (platform != null && platform.toLowerCase(Locale.ROOT).startsWith("win")) {
            return Resolver.key(file).startsWith(Resolver.key(prefix));
        }
        return file.startsWith(prefix);
    }

    private StateFile withoutLocalOwner(StateFile old, String prefix) throws PackageException {
        if (!side.equals(old.side) || !devicePlatform.equals(old.platform)) return null;
        StateFile.Pkg owner = null;
        for (StateFile.Pkg pkg : old.packages) {
            for (String file : pkg.files) {
                if (!pathUnderPrefix(file, prefix, old.platform)) continue;
                if (owner != null && owner != pkg) return null;
                owner = pkg;
            }
        }
        if (owner == null) return old;
        if (!droppableLocalOwner(old, owner, prefix)) return null;
        List<StateFile.Pkg> kept = new ArrayList<>(old.packages);
        kept.remove(owner);
        return old.with(kept);
    }

    private static boolean droppableLocalOwner(StateFile state, StateFile.Pkg owner, String prefix)
            throws PackageException {
        if (!owner.explicit) return false;
        if (Source.parse(owner.ref).kind != Source.Kind.LOCAL) return false;
        Manifest.Entry entry = owner.manifest.entry(owner.variant, state.side, state.platform);
        if (entry == null || !entry.deps.isEmpty() || Hooks.hasCommands(entry)
                || !entry.preserve.isEmpty() || !entry.purge.isEmpty()) {
            return false;
        }
        for (String file : owner.files) {
            if (!pathUnderPrefix(file, prefix, state.platform)) return false;
        }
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

    /**
     * Reads a local package (protocol/lip-package.7.scd, "Local paths"; protocol/lip-sdk.3.scd, {@code Engine.readLocal}).
     * Natively recognizes {@code *.toml}, {@code *.mcmodpack}, and ZIP/directory archives with {@code lip.toml} or
     * {@code tooth.json} at root; delegates all other local files/directories to {@link SourceProvider#readLocal}.
     */
    public LocalPackage readLocal(File path, Cancel cancel) throws LipException {
        PackageException.checkCancel(cancel);
        if (path == null || !path.exists()) {
            throw new PackageException(PackageException.Kind.LOCAL_NOT_FOUND,
                    path == null ? "" : path.getPath(), path + " does not exist");
        }
        StateFile sf = load(null);
        String plat = sf == null ? devicePlatform : sf.platform;
        File abs = path.getAbsoluteFile();
        String lower = abs.getName().toLowerCase(Locale.ROOT);
        try {
            if (abs.isFile() && lower.endsWith(".toml")) {
                byte[] toml = Files.readAllBytes(abs.toPath());
                Manifest m = Manifest.parseToml(toml);
                return new LocalPackage(m.id, m.version, infoName(m), LocalPackage.PACKAGE, toml, abs, null, side, plat);
            }
            if (abs.isFile() && lower.endsWith(".mcmodpack")) {
                try (Archive a = Archive.zip(abs)) {
                    byte[] toml = a.read(Manifest.FILE), tooth = toml == null ? a.read(ToothCompat.FILE) : null;
                    Manifest m = Manifest.read(toml, tooth, side, plat, null);
                    Manifest.Entry entry = m.entry("", side, plat);
                    if (entry != null && (!entry.modpack || !Resolver.hasGameDependency(entry))) {
                        throw new PackageException(PackageException.Kind.NOT_A_MODPACK, path.getPath(),
                                path + " is not a modpack with a game dependency");
                    }
                    return new LocalPackage(m.id, m.version, infoName(m), LocalPackage.PACKAGE,
                            toml != null ? toml : tooth, abs, null, side, plat);
                }
            }
            // Try native LeviMC package (ZIP or directory with lip.toml or tooth.json at root).
            Archive nativeArchive = null;
            try {
                nativeArchive = Archive.local(abs);
            } catch (PackageException notZip) {
                if (notZip.kind != PackageException.Kind.INVALID_PACKAGE) throw notZip;
            }
            if (nativeArchive != null) {
                try {
                    if (nativeArchive.isFile(Manifest.FILE) || nativeArchive.isFile(ToothCompat.FILE)) {
                        byte[] toml = nativeArchive.read(Manifest.FILE);
                        byte[] tooth = toml == null ? nativeArchive.read(ToothCompat.FILE) : null;
                        Manifest m = Manifest.read(toml, tooth, side, plat, null);
                        return new LocalPackage(m.id, m.version, infoName(m), LocalPackage.PACKAGE,
                                toml != null ? toml : tooth, abs, null, side, plat);
                    }
                } finally {
                    nativeArchive.close();
                }
            }
            // Delegate unrecognized local path to Host.sourceProvider.readLocal.
            if (sourceProvider == null) {
                throw new PackageException(PackageException.Kind.LOCAL_NOT_A_PACKAGE, path.getPath(),
                        path + " is not a package");
            }
            ProvidedPackage pp = sourceProvider.readLocal(abs, side, plat, cancel);
            if (pp == null || pp.manifest() == null) {
                throw new PackageException(PackageException.Kind.LOCAL_NOT_A_PACKAGE, path.getPath(),
                        path + " is not a package");
            }
            Manifest m = Manifest.parseToml(pp.manifest());
            Map<String, byte[]> entries = null;
            ArchiveReader reader = pp.archive();
            if (reader != null) {
                entries = new LinkedHashMap<>();
                try {
                    for (String f : reader.files()) {
                        PackageException.checkCancel(cancel);
                        entries.put(f, reader.open(f, cancel));
                    }
                } finally {
                    reader.close();
                }
            }
            String name = pp.name() != null ? pp.name() : infoName(m);
            String type = pp.contentType() != null && !pp.contentType().isEmpty()
                    ? pp.contentType() : LocalPackage.PACKAGE;
            return new LocalPackage(m.id, m.version, name, type, pp.manifest(), abs, entries, side, plat);
        } catch (LipException e) {
            throw e;
        } catch (IOException | IllegalArgumentException e) {
            throw new PackageException(PackageException.Kind.LOCAL_NOT_A_PACKAGE, path.getPath(),
                    "Cannot read " + path + ": " + e.getMessage(), e);
        }
    }

    private static String infoName(Manifest m) {
        JsonElement info = m.json.get("info");
        JsonElement name = info != null && info.isJsonObject() ? info.getAsJsonObject().get("name") : null;
        return name != null && name.isJsonPrimitive() ? name.getAsString() : null;
    }

    /**
     * Keeps the archive of {@code p} in this workspace, at {@code .lip/local/<sha256>} (lip-sdk(3), "Local content",
     * {@code Engine.store}); returns that file, the package argument that installs it.
     */
    public File store(LocalPackage p, Cancel cancel) throws LipException {
        PackageException.checkCancel(cancel);
        if (p == null) {
            throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, null, "LocalPackage is required");
        }
        try {
            if (p.archiveEntries != null) {
                Map<String, byte[]> entries = new LinkedHashMap<>();
                entries.put(Manifest.FILE, p.manifest());
                for (Map.Entry<String, byte[]> e : p.archiveEntries.entrySet()) {
                    if (!Manifest.FILE.equals(e.getKey())) entries.put(e.getKey(), e.getValue());
                }
                return LocalSources.importEntries(root, entries);
            }
            if (p.path == null) {
                return LocalSources.importEntries(root, Collections.singletonMap(Manifest.FILE, p.manifest()));
            }
            if (p.path.isDirectory()) return LocalSources.importDirectory(root, LocalSources.fileNode(p.path));
            if (!p.path.getName().toLowerCase(Locale.ROOT).endsWith(".toml")) {
                return LocalSources.importArchive(root, p.path.getName(), () -> new FileInputStream(p.path));
            }
            return LocalSources.importEntries(root, Collections.singletonMap(Manifest.FILE, Files.readAllBytes(p.path.toPath())));
        } catch (IOException e) {
            throw Journal.io("Cannot keep " + (p.path != null ? p.path : p.id()) + " in " + LocalSources.DIR_NAME, e);
        }
    }

    private File storeProvidedCandidate(Resolver.Candidate c) throws PackageException {
        try {
            Map<String, byte[]> entries = new LinkedHashMap<>();
            entries.put(Manifest.FILE, c.rawManifest != null ? c.rawManifest
                    : c.manifest.json.toString().getBytes(StandardCharsets.UTF_8));
            Archive a = c.archive();
            for (String f : a.files()) {
                if (!Manifest.FILE.equals(f)) entries.put(f, a.read(f));
            }
            return LocalSources.importEntries(root, entries);
        } catch (IOException e) {
            throw Journal.io("Cannot keep " + c.identity + " in " + LocalSources.DIR_NAME, e);
        }
    }

    public GameVersion game(Cancel cancel) throws LipException {
        PackageException.checkCancel(cancel);
        GameVersion v = installedGameVersion(cancel);
        String g = gameVersionString(v);
        StateFile s = load(null);
        StateFile.Game recorded = s == null ? null : s.game;
        if (recorded != null && (v == null || Versions.gamesEqual(recorded.build, v.build())
                || Virtual.versionsOf(recorded.build).contains(g))) {
            return gameVersion(recorded.build, recorded.buildHint);
        }
        if (v == null) return null;
        return v.buildHint().isEmpty() ? VersionsInternal.withBuildHint(v, recordedHint(side, devicePlatform, "")) : v;
    }

    static String gameVersionString(GameVersion v) {
        return v == null ? null : v.patch() != null ? v.patch() : v.release();
    }

    static GameVersion gameOfVersion(String version) {
        if (version == null) return null;
        java.util.regex.Matcher m = java.util.regex.Pattern.compile("([0-9]+\\.[0-9]+\\.[0-9]+)-patch\\.([0-9]+)").matcher(version);
        return Versions.parseGame(m.matches() ? m.group(1) + "." + m.group(2) : version);
    }

    static GameVersion gameVersion(String build, String hint) {
        GameVersion v = Versions.parseGame(build);
        return v == null ? null : VersionsInternal.withBuildHint(v, hint);
    }

    public List<InstalledPackage> packages(Cancel cancel) throws LipException {
        PackageException.checkCancel(cancel);
        return state().packages;
    }

    State state() throws PackageException {
        StateFile s = load(null);
        return new State(s == null ? new StateFile(side, devicePlatform, Collections.<StateFile.Pkg>emptyList()) : s);
    }

    static String checkPackageFile(byte[] data) {
        try {
            Manifest.parseToml(data);
            return null;
        } catch (PackageException e) {
            return e.getMessage();
        }
    }

    static final class PackageInfo {
        private final String id, version, name, description;
        private final boolean hasEntry;
        private final boolean modpack;
        private final Map<String, String> deps;

        public String id() { return id; }
        public String version() { return version; }
        public String name() { return name; }
        public String description() { return description; }
        public boolean hasEntry() { return hasEntry; }
        public boolean modpack() { return modpack; }
        public Map<String, String> deps() { return deps; }

        PackageInfo(Manifest m, Manifest.Entry e) {
            id = m.id;
            version = m.version;
            JsonObject info = m.json.has("info") && m.json.get("info").isJsonObject() ? m.json.getAsJsonObject("info") : null;
            name = info != null && info.has("name") ? info.get("name").getAsString() : null;
            description = info != null && info.has("description") ? info.get("description").getAsString() : null;
            hasEntry = e != null;
            modpack = e != null && e.modpack;
            deps = Collections.unmodifiableMap(e == null ? Collections.<String, String>emptyMap() : new LinkedHashMap<>(e.deps));
        }
    }

    static PackageInfo readPackage(File archive, String platform) throws PackageException {
        return readPackage(archive, SIDE, platform);
    }

    static PackageInfo readPackage(File archive, String side, String platform) throws PackageException {
        checkSide(side);
        try (Archive a = Archive.local(archive)) {
            Manifest m;
            try {
                m = Manifest.read(a.read(Manifest.FILE), a.read(ToothCompat.FILE), side, platform, null);
            } catch (IOException e) {
                throw new PackageException(PackageException.Kind.INVALID_PACKAGE, null, "Cannot read " + archive + ": " + e.getMessage(), e);
            }
            return new PackageInfo(m, m.entry("", side, platform));
        }
    }

    static final class Plan {
        private final List<InstalledPackage> install = new ArrayList<>(), uninstall = new ArrayList<>();
        private final List<String> markExplicit = new ArrayList<>(), unmarkExplicit = new ArrayList<>();
        String game;
        String gameBuildHint = "";
        String gameBuild;
        final List<PlannedPackage> packages = new ArrayList<>();

        public List<InstalledPackage> install() { return install; }
        public List<InstalledPackage> uninstall() { return uninstall; }
        public List<String> markExplicit() { return markExplicit; }
        public List<String> unmarkExplicit() { return unmarkExplicit; }
        public String game() { return game; }
        public String gameBuildHint() { return gameBuildHint; }
        public List<PlannedPackage> packages() { return packages; }

        public Plan() {
        }

        public boolean isEmpty() {
            return install.isEmpty() && uninstall.isEmpty() && markExplicit.isEmpty() && unmarkExplicit.isEmpty()
                    && game == null;
        }
    }

    static void plannedPackages(Plan plan, StateFile old, List<Resolver.Member> added, String current, Resolver r) {
        if (plan.game != null) {
            GameVersion g = gameVersion(plan.gameBuild != null ? plan.gameBuild : Virtual.build(plan.game),
                    recordedHint(old.side, old.platform, plan.gameBuildHint));
            plan.packages.add(new PlannedPackage(SourceChecks.MINECRAFT, plan.game, current == null ? PlannedPackage.INSTALL
                    : PlannedPackage.REPLACE, false, g));
        }
        Set<String> addedKeys = new HashSet<>();
        for (Resolver.Member m : added) addedKeys.add(Resolver.key(m.candidate.identity));
        for (InstalledPackage p : plan.uninstall) {
            if (addedKeys.contains(Resolver.key(p.identity()))) continue;
            plan.packages.add(new PlannedPackage(p.identity(), p.version(), PlannedPackage.UNINSTALL, fromTooth(old, p.identity(), r), null));
        }
        for (Resolver.Member m : added) {
            Resolver.Candidate c = m.candidate;
            boolean was = find(old, c.identity) != null;
            plan.packages.add(new PlannedPackage(c.identity, c.version(), was ? PlannedPackage.REPLACE : PlannedPackage.INSTALL,
                    c.manifest.packageFile.equals(ToothCompat.FILE), null));
        }
        List<String> marks = new ArrayList<>(plan.markExplicit);
        marks.addAll(plan.unmarkExplicit);
        for (String i : marks) {
            if (addedKeys.contains(Resolver.key(i))) continue;
            StateFile.Pkg p = find(old, i);
            plan.packages.add(new PlannedPackage(p.identity(), p.manifest.version, PlannedPackage.MARK, fromTooth(old, i, r), null));
        }
    }

    private static boolean fromTooth(StateFile old, String identity, Resolver r) {
        StateFile.Pkg p = find(old, identity);
        if (p.manifest.json.has(Resolver.READ_FROM) || !r.roleVariants) return new InstalledPackage(p, old.side, old.platform).fromToothJson();
        try {
            return r.installed(p).origin() == Resolver.Origin.TOOTH_JSON;
        } catch (PackageException e) {
            return false;
        }
    }

    static void checkSupportedAssets(List<Resolver.Member> added, AssetHandler handler) throws PackageException {
        for (Resolver.Member m : added) {
            Resolver.Candidate c = m.candidate;
            for (Manifest.Asset a : c.entry.assets) {
                if (!a.isBuiltIn() && (handler == null || !handler.handles(a.type))) {
                    throw new PackageException(PackageException.Kind.UNSUPPORTED_ASSET, c.source.toString(),
                            "Cannot install " + c.identity + ": asset type \"" + a.type
                                    + "\" is not built into the core SDK and no AssetHandler handles it");
                }
            }
        }
    }

    /** What the user configuration says of one operation (lip-sdk(3), "Configuration of an operation"). */
    static final class Configured {
        final Http http;
        final boolean runHooks;

        private Configured(Http http, boolean runHooks) {
            this.http = http;
            this.runHooks = runHooks;
        }
    }

    /** Reads the user configuration at the start of an operation. */
    Configured configured(Cancel cancel, Reporter listener) throws LipException {
        String proxy = githubProxy;
        boolean runHooks = true;
        if (host != null && host.configProvider() != null) {
            Map<String, String> settings = new HashMap<>();
            for (Setting s : Config.open(host, null).list(Scope.USER, cancel)) settings.put(s.key(), s.value());
            runHooks = !"false".equals(settings.get(Config.RUN_HOOKS));
            if (proxy == null) {
                String value = settings.get(Config.GITHUB_PROXY);
                proxy = GithubProxyCore.effective(value, value != null, () -> RegionCore.isMainlandChina(host.environment()));
            }
        }
        return new Configured(new Http(client, cache.dir(), proxy, cancel, listener), runHooks);
    }

    private Plan run(Action op, List<String> args, OperationOptions options, Cancel cancel, Reporter listener,
                     boolean planOnly) throws LipException {
        PackageException.checkCancel(cancel);
        boolean dryRun = planOnly || options.dryRun();
        Configured configured = configured(cancel, listener);
        Http http = configured.http;
        boolean ignoreScripts = options.ignoreScripts() || !configured.runHooks;
        Journal journal = dryRun ? null : Journal.lock(root);
        boolean storedLocal = false;
        try {
            if (Journal.exists(root)) {
                if (journal != null) journal.recover(listener);
                else listener.warning("An operation on this workspace was interrupted; the dry run plans with the workspace as it is");
            }
            StateFile old = load(new Git(http));
            boolean migrated = old != null && !new File(root, StateFile.PATH).exists();
            if (old == null) old = new StateFile(side, devicePlatform, Collections.<StateFile.Pkg>emptyList());
            if (!old.side.equals(side)) {
                throw new PackageException(PackageException.Kind.ENV_MISMATCH, null, "The state file " + StateFile.PATH
                        + " records the side \"" + old.side + "\" in its \"side\" field, but this is a " + side
                        + " workspace (\"" + side + "\").");
            }
            if (!dryRun) old = migrateLocalSources(old, listener);
            GameVersion current = installedGameVersion(cancel);
            String game = gameVersionString(current);
            try (Resolver r = new Resolver(side, old.platform, http, game)) {
                r.sourceProvider = sourceProvider;
                r.gameVersion = current;
                r.cancel = cancel;
                r.gameInstallable = gameProvider != null;
                if (old.game != null) r.gameHint = old.game.buildHint;
                r.noDependencies = options.noDependencies();
                r.roleVariants = legacyRoleVariants && Manifest.SIDE_CLIENT.equals(side);
                {
                    List<Resolver.Member> members = solve(op, args, old, r, options.noDependencies(),
                            gameProvider != null);
                    Map<String, StateFile.Pkg> byKey = new HashMap<>();
                    for (StateFile.Pkg p : old.packages) byKey.put(Resolver.key(p.identity()), p);
                    Set<String> kept = new HashSet<>();
                    for (Resolver.Member m : members) {
                        String key = Resolver.key(m.candidate.identity);
                        StateFile.Pkg o = byKey.get(key);
                        if (o != null && m.candidate.sameAs(o)) kept.add(key);
                    }
                    keepOverriders(old, kept);
                    List<Resolver.Member> added = new ArrayList<>();
                    Plan plan = new Plan();
                    gameChange(r.gameNeeds, plan, http, old.side, old.platform, game);
                    for (Resolver.Member m : members) {
                        String key = Resolver.key(m.candidate.identity);
                        StateFile.Pkg o = byKey.get(key);
                        if (!kept.contains(key)) {
                            added.add(m);
                            continue;
                        }
                        if (m.explicit && !o.explicit) plan.markExplicit.add(o.identity());
                        if (!m.explicit && o.explicit) plan.unmarkExplicit.add(o.identity());
                    }
                    List<StateFile.Pkg> removed = new ArrayList<>();
                    for (StateFile.Pkg p : old.packages) if (!kept.contains(Resolver.key(p.identity()))) removed.add(0, p);

                    checkSupportedAssets(added, assetHandler);

                    if (planOnly) {
                        dryRunPlan(old, members, added, removed, plan, listener);
                        plannedPackages(plan, old, added, game, r);
                        return plan;
                    }

                    Map<String, Set<String>> overridable = overridable(members);
                    Map<String, AssetPlanResult> planCache = new HashMap<>();
                    Workspace planned = new Workspace(root, old.platform, old.packages, null, false, cancel, listener,
                            protectedDirs, assetHandler, planCache);
                    planned.overridable(overridable);
                    Map<String, List<String>> files = steps(planned, r, removed, added);
                    PackageException.checkCancel(cancel);

                    if (dryRun) {
                        dryRunPlan(old, members, added, removed, plan, listener);
                        plannedPackages(plan, old, added, game, r);
                        return plan;
                    }

                    if (plan.game != null) {
                        boolean ok;
                        try {
                            ok = confirmer.confirmGame(current, wantedGame(plan), cancel);
                        } catch (LipException e) {
                            throw PackageException.fromHost("Cannot confirm game", e);
                        }
                        if (!ok) {
                            throw new PackageException(PackageException.Kind.GAME_VERSION_UNSUPPORTED, null, "The game "
                                    + plan.game + " that the packages need was not installed: the user declined"
                                    + (game == null ? "" : " to replace the game " + game));
                        }
                    }
                    listener.info("Uninstalling " + removed.size() + ", installing " + added.size() + " packages");
                    HookAnswer hooks = confirmHooks(ignoreScripts, r, removed, added, byKey, confirmer,
                            commandRunner != null, listener, cancel);
                    PackageException.checkCancel(cancel);

                    Map<String, String> storedRefs = new HashMap<>();
                    for (Resolver.Member m : added) {
                        if (m.candidate.localStore) {
                            File stored = storeProvidedCandidate(m.candidate);
                            storedRefs.put(Resolver.key(m.candidate.identity), Source.fileUri(stored.getAbsolutePath()));
                            storedLocal = true;
                        }
                    }

                    if (plan.game != null) {
                        installGame(plan, cancel, listener);
                        if (plan.gameBuild != null) {
                            old = old.with(new StateFile.Game(plan.gameBuild, recordedHint(old.side, old.platform, plan.gameBuildHint)));
                            try {
                                TextFormats.writeAtomically(new File(root, StateFile.PATH), old.toJson());
                            } catch (IOException e) {
                                throw Journal.io("Cannot write the state file", e);
                            }
                        }
                    }
                    if (!removed.isEmpty() || !added.isEmpty()) {
                        journal.begin();
                        StateFile next;
                        try {
                            Workspace w = new Workspace(root, old.platform, old.packages, journal, !ignoreScripts,
                                    cancel, listener, protectedDirs, assetHandler, planCache);
                            w.commandRunner(commandRunner);
                            w.skipHooks(hooks.skipInstall, hooks.skipUninstall);
                            w.overridable(overridable);
                            files = steps(w, r, removed, added);
                            w.finalizeAssets();
                            next = newState(old, members, byKey, files, storedRefs, w, plan, hooks, r);
                            journal.commit(next.toJson());
                        } catch (PackageException | RuntimeException e) {
                            try {
                                journal.undo();
                                Workspace.pruneOverrides(root, old, listener);
                            } catch (PackageException u) {
                                e.addSuppressed(u);
                            }
                            throw e;
                        }
                        Workspace.pruneOverrides(root, next, listener);
                    } else {
                        try {
                            TextFormats.writeAtomically(new File(root, StateFile.PATH),
                                    newState(old, members, byKey, files, storedRefs, planned, plan, hooks, r).toJson());
                        } catch (IOException e) {
                            throw Journal.io("Cannot write the state file", e);
                        }
                    }
                    for (StateFile.Pkg p : removed) plan.uninstall.add(new InstalledPackage(p, old.side, old.platform));
                    plannedPackages(plan, old, added, game, r);
                    if (migrated) new File(root, TOOTH_LOCK).delete();
                    pruneLocalStore(listener);
                    return plan;
                }
            }
        } catch (PackageException | RuntimeException e) {
            if (storedLocal && !Journal.exists(root)) pruneLocalStore(listener);
            throw e;
        } finally {
            if (journal != null) journal.close();
        }
    }

    void pruneLocalStore(Reporter listener) {
        File dir = LocalSources.localDir(root);
        String[] names = dir.list();
        if (names == null) return;
        Set<String> recorded = new HashSet<>();
        try {
            StateFile state = load(null);
            if (state != null) {
                for (StateFile.Pkg p : state.packages) {
                    Source s = Source.parse(p.ref);
                    if (s.kind == Source.Kind.LOCAL) recorded.add(canonical(new File(s.location)));
                }
            }
        } catch (PackageException e) {
            return;
        }
        for (String n : names) {
            File f = new File(dir, n);
            if (n.startsWith(".") || recorded.contains(canonical(f))) continue;
            if (!Cache.delete(f)) listener.warning("Cannot delete " + f);
        }
        String[] left = dir.list();
        if (left != null && left.length == 0 && !dir.delete()) listener.warning("Cannot delete " + dir);
    }

    private static String canonical(File f) {
        try {
            return f.getCanonicalPath();
        } catch (IOException e) {
            return f.getAbsolutePath();
        }
    }

    GameVersion installedGameVersion(Cancel cancel) throws PackageException {
        if (gameProvider == null) return null;
        try {
            return gameProvider.installed(root, cancel);
        } catch (LipException e) {
            PackageException.checkCancel(cancel);
            throw PackageException.fromHost("Cannot read the game of the workspace", e);
        }
    }

    static GameVersion wantedGame(Plan plan) {
        GameVersion v = plan.gameBuild != null ? Versions.parseGame(plan.gameBuild) : null;
        if (v == null) v = gameOfVersion(plan.game);
        return v == null ? null : VersionsInternal.withBuildHint(v, plan.gameBuildHint);
    }

    void installGame(Plan plan, Cancel cancel, Reporter listener) throws PackageException {
        listener.info("Installing the game " + plan.game + (plan.gameBuildHint.isEmpty() ? "" : " (" + plan.gameBuildHint + ")"));
        try {
            gameProvider.install(root, wantedGame(plan), plan.gameBuildHint, listener, cancel);
        } catch (LipException e) {
            PackageException.checkCancel(cancel);
            throw PackageException.fromHost("Cannot install the game " + plan.game, e);
        }
        PackageException.checkCancel(cancel);
    }

    private static PackageException noRunner(String identity) {
        return new PackageException(PackageException.Kind.HOOK_FAILED, identity, identity + " has hook commands, and "
                + HostInternals.appName() + " runs no commands (no command runner); skip them with the option ignoreScripts");
    }

    private static void gameChange(List<Resolver.GameNeed> needs, Plan plan, Http http, String side, String platform,
                                   String current) throws PackageException {
        boolean change = false;
        for (Resolver.GameNeed n : needs) change |= !n.satisfied;
        if (!change) return;
        List<String> ranges = new ArrayList<>();
        String hint = "", exact = null;
        for (Resolver.GameNeed n : needs) {
            Source s = n.request.source;
            String range = n.request.range != null ? n.request.range.trim() : s.version != null ? s.version.toString() : null;
            if (range != null && !ranges.contains(range)) ranges.add(range);
            if (range != null && exact == null && SemVerCore.parse(range) != null) exact = range;
            String h = Virtual.buildHint(s);
            if (!h.isEmpty() && !hint.isEmpty() && !h.equals(hint)) {
                throw new PackageException(PackageException.Kind.UNSATISFIABLE, s.toString(), "The dependencies on the game"
                        + " ask for the builds " + hint + " and " + h);
            }
            if (!h.isEmpty()) hint = h;
        }
        Map<String, String> offered = new java.util.TreeMap<>((a, b) -> SemVerCore.parse(b).compareTo(SemVerCore.parse(a)));
        List<String> builds;
        try {
            builds = gameBuilds(http, side, platform, hint);
        } catch (PackageException e) {
            if (exact == null || e.kind != PackageException.Kind.NETWORK) throw e;
            builds = Collections.emptyList();
        }
        for (String build : builds) {
            for (String v : Virtual.versionsOf(build)) if (!offered.containsKey(v)) offered.put(v, build);
        }
        if (exact != null && !offered.containsKey(exact)) offered.put(exact, Virtual.build(exact));
        for (Map.Entry<String, String> o : offered.entrySet()) {
            boolean all = true;
            for (String r : ranges) all &= Virtual.satisfies(o.getKey(), r);
            if (!all) continue;
            String precise = o.getValue() == null ? null : Virtual.version(o.getValue());
            String chosen = precise != null ? precise : o.getKey();
            if (current != null && chosen.equals(Virtual.version(current))) return;
            plan.game = chosen;
            plan.gameBuild = o.getValue();
            plan.gameBuildHint = hint;
            return;
        }
        throw new PackageException(PackageException.Kind.GAME_VERSION_UNSUPPORTED, null, "No version of the game that"
                + " levimc.org lists for the " + side + " of " + platform + (hint.isEmpty() ? "" : " (" + hint + ")")
                + " satisfies " + String.join(", ", ranges));
    }

    static List<String> gameBuilds(Http http, String side, String platform, String hint) throws PackageException {
        List<String> out = new ArrayList<>();
        if (Manifest.SIDE_SERVER.equals(side)) {
            String member = hint.equals("windows") ? "server/win-x64" : hint.equals("linux") ? "server/linux-x64"
                    : "win-x64".equalsIgnoreCase(platform) ? "server/win-x64"
                    : "linux-x64".equalsIgnoreCase(platform) ? "server/linux-x64" : null;
            byte[] list = member == null ? null : http.getOrNull(SERVER_BUILDS);
            if (list == null) return out;
            try {
                JsonElement builds = TextFormats.parseJson(list).getAsJsonObject().get(member);
                if (builds != null && builds.isJsonArray()) {
                    for (JsonElement b : builds.getAsJsonArray()) {
                        if (b.isJsonPrimitive() && b.getAsJsonPrimitive().isString()) out.add(b.getAsString());
                    }
                }
            } catch (IllegalArgumentException | IllegalStateException e) {
                throw new PackageException(PackageException.Kind.NETWORK, null, SERVER_BUILDS + " is not a list of builds: "
                        + e.getMessage(), e);
            }
            return out;
        }

        String url = ClientVersionsCore.url(platform);
        byte[] list = url == null ? null : http.getOrNull(url);
        if (list == null) return out;
        for (ClientVersionsCore.ClientVersionEntry v : ClientVersionsCore.releases(
                ClientVersionsCore.read(platform, new String(list, StandardCharsets.UTF_8)))) {
            out.add(v.version);
        }
        return out;
    }

    static String recordedHint(String side, String platform, String hint) {
        if (!Manifest.SIDE_SERVER.equals(side)) return "";
        if (!hint.isEmpty()) return hint;
        return platform.toLowerCase(Locale.ROOT).startsWith("win-") ? "windows" : "linux";
    }

    static final String SERVER_BUILDS = "https://levimc.org/api/v5/mc/bds/versions/index.json";

    static Plan dryRunPlan(StateFile old, List<Resolver.Member> members, List<Resolver.Member> added,
                           List<StateFile.Pkg> removed, Plan plan, Reporter listener) {
        for (StateFile.Pkg p : removed) {
            plan.uninstall.add(new InstalledPackage(p, old.side, old.platform));
            listener.info("Would uninstall " + p.identity() + " " + p.manifest.version);
        }
        if (plan.game != null) listener.info("Would install the game " + plan.game);
        for (Resolver.Member m : members) {
            if (!added.contains(m)) continue;
            Resolver.Candidate c = m.candidate;
            StateFile.Pkg p = new StateFile.Pkg(c.manifest, c.source.variant, m.explicit, c.source.toString(), c.commit,
                    Collections.<String>emptyList());
            plan.install.add(new InstalledPackage(p, old.side, old.platform));
            listener.info("Would install " + c.identity + " " + c.version());
        }
        for (String i : plan.markExplicit) listener.info("Would mark " + i + " explicitly installed");
        for (String i : plan.unmarkExplicit) listener.info("Would mark " + i + " installed as a dependency");
        return plan;
    }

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

    static void keepOverriders(StateFile old, Set<String> kept) {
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

    /** The steps of an operation (design 1.5): uninstalls in reverse installation order, then installs in order. */
    static Map<String, List<String>> steps(Workspace w, Resolver r, List<StateFile.Pkg> removed,
                                           List<Resolver.Member> added) throws PackageException {
        for (StateFile.Pkg p : removed) w.uninstall(p, r.installed(p).entry);
        Map<String, List<String>> files = new HashMap<>();
        for (Resolver.Member m : added) {
            String key = Resolver.key(m.candidate.identity);
            files.put(key, w.install(r, m.candidate));
        }
        return files;
    }

    static final class HookAnswer {
        final boolean mayRun;
        final Set<String> skipInstall = new HashSet<>(), skipUninstall = new HashSet<>();

        HookAnswer(boolean mayRun) {
            this.mayRun = mayRun;
        }
    }

    static HookAnswer confirmHooks(boolean ignoreScripts, Resolver r, List<StateFile.Pkg> removed,
                                   List<Resolver.Member> added, Map<String, StateFile.Pkg> byKey,
                                   Confirmer confirmer, boolean hasRunner, Reporter listener, Cancel cancel)
            throws PackageException {
        HookAnswer a = new HookAnswer(!ignoreScripts);
        if (ignoreScripts) return a;
        if (!hasRunner) {
            for (StateFile.Pkg p : removed) {
                if (Hooks.hasUninstallCommands(r.installed(p).entry)) throw noRunner(p.identity());
            }
            for (Resolver.Member m : added) if (Hooks.hasCommands(m.candidate.entry)) throw noRunner(m.candidate.identity);
        }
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
            text.append("\n  ").append(q.identity()).append(q.uninstall() ? " (uninstalling)" : "");
            for (String c : q.commands()) text.append("\n    ").append(c);
        }
        listener.info(text.toString());
        boolean hooksOk;
        try {
            hooksOk = confirmer.confirmHooks(Collections.unmodifiableList(asks), cancel);
        } catch (LipException e) {
            throw PackageException.fromHost("Cannot confirm hooks", e);
        }
        if (hooksOk) {
            listener.info("Running the hook commands");
        } else {
            listener.warning("Skipping the hook commands that were not confirmed");
            a.skipInstall.addAll(install);
            a.skipUninstall.addAll(uninstall);
        }
        return a;
    }

    static StateFile newState(StateFile old, List<Resolver.Member> members, Map<String, StateFile.Pkg> byKey,
                              Map<String, List<String>> files, Map<String, String> storedRefs,
                              Workspace w, Plan plan, HookAnswer hooks, Resolver r) throws PackageException {
        List<StateFile.Pkg> pkgs = new ArrayList<>();
        for (Resolver.Member m : members) {
            Resolver.Candidate c = m.candidate;
            String key = Resolver.key(c.identity);
            List<String> f = files.get(key);
            StateFile.Pkg o = byKey.get(key);
            String recorded = o == null ? null : o.hooksConfirmed;
            String confirmed = f != null && Hooks.hasCommands(c.entry) && hooks.mayRun && !hooks.skipInstall.contains(key)
                    ? Hooks.hash(c.entry) : recorded;
            String ref = storedRefs != null && storedRefs.containsKey(key) ? storedRefs.get(key) : c.source.toString();
            StateFile.Pkg p = f == null ? o.kept(m.explicit, ref)
                    : new StateFile.Pkg(r.roleVariants ? marked(c.manifest, readFrom(c)) : c.manifest,
                    c.source.variant, m.explicit, ref, c.commit, f, w.assetDataOf(key), confirmed, w.overridesOf(key));
            String readFrom = f == null && r.roleVariants ? r.readFrom(o) : null;
            if (readFrom != null) p = p.withManifest(marked(p.manifest, readFrom));
            pkgs.add(p);
            if (f != null) plan.install.add(new InstalledPackage(p, old.side, old.platform));
        }
        return old.with(pkgs);
    }

    private static String readFrom(Resolver.Candidate c) {
        switch (c.origin()) {
            case TOOTH_JSON:
                return ToothCompat.FILE;
            case PACKAGE_FILE:
                return Manifest.FILE;
            default:
                return null;
        }
    }

    private static Manifest marked(Manifest m, String file) throws PackageException {
        if (file == null || new com.google.gson.JsonPrimitive(file).equals(m.json.get(Resolver.READ_FROM))) return m;
        JsonObject json = m.json.deepCopy();
        json.addProperty(Resolver.READ_FROM, file);
        return Manifest.of(json);
    }

    private static List<Resolver.Member> solve(Action op, List<String> args, StateFile old, Resolver r,
                                               boolean noDependencies, boolean hostGame)
            throws PackageException {
        List<Resolver.Request> requests = new ArrayList<>();
        Set<String> targets = new HashSet<>();
        Set<String> replaced = new HashSet<>();
        for (String a : args) {
            Source game = virtualArgument(a);
            if (game != null) {
                if (op == Action.UNINSTALL) {
                    throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, a, a + " is the game, which is no"
                            + " package: uninstalling leaves the game of the workspace as it is");
                }
                if (!hostGame) {
                    throw new PackageException(PackageException.Kind.NO_PACKAGE_FOUND, a, a + " is the game, which the"
                            + " host sets up for the workspace; it is no package");
                }
                String why = Virtual.checkVariant(game.location, game.variant);
                if (why != null) throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, a, why);
                if (!targets.add(Resolver.key(Virtual.canonical(game.location)))) {
                    throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, a, "Two arguments request the game");
                }
                requests.add(new Resolver.Request(game, null, true, op == Action.UPDATE, true, null));
                continue;
            }
            Source s = op == Action.UNINSTALL ? null : Source.parse(a);
            String identity = s == null ? a : s.kind == Source.Kind.REPO ? s.identity(s.location) : first(r.resolve(s, null, op == Action.UPDATE));
            StateFile.Pkg p = find(old, identity);
            Resolver.Candidate first = s == null || !r.roleVariants ? null : r.resolve(s, null, op == Action.UPDATE).get(0);
            String replaces = first == null ? null : roleReplaced(a, old, r, first);
            String range = null;
            if (replaces != null) {
                replaced.add(Resolver.key(replaces));
                range = "=" + first.version();
            }
            if (p == null && op != Action.INSTALL && replaces == null) {
                throw new PackageException(PackageException.Kind.NOT_INSTALLED, a, a + " is not installed");
            }
            if (op == Action.UNINSTALL && !p.explicit && !noDependencies) {
                throw new PackageException(PackageException.Kind.NOT_EXPLICIT, a, a + " is not explicitly installed");
            }
            if (op == Action.INSTALL && p != null && p.explicit) {
                Resolver.Candidate c = s.kind == Source.Kind.REPO ? null : r.resolve(s, null, false).get(0);
                if (c == null || !Resolver.key(c.manifest.id).startsWith(Resolver.INTERNAL)) {
                    throw new PackageException(PackageException.Kind.ALREADY_EXPLICITLY_INSTALLED, a, p.identity() + " is already explicitly installed");
                }
                if (c.version().equals(p.manifest.version)) {
                    if (replaces != null) replaced.remove(Resolver.key(replaces));
                    if (!targets.add(Resolver.key(identity))) {
                        throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, a, "Two package arguments request " + identity);
                    }
                    requests.add(new Resolver.Request(Source.parse(p.ref), null, true, false, true, null));
                    continue;
                }
            }
            String key = Resolver.key(identity);
            if (!targets.add(key) && s != null) {
                throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, a, "Two package arguments request " + identity);
            }
            if (s != null) requests.add(new Resolver.Request(s, range, true, op == Action.UPDATE, op == Action.INSTALL || p == null, null));
        }
        for (StateFile.Pkg p : old.packages) {
            if (!p.explicit && !noDependencies || targets.contains(Resolver.key(p.identity()))
                    || replaced.contains(Resolver.key(p.identity()))) continue;
            Source s = Source.parse(p.ref);
            boolean update = op == Action.UPDATE && args.isEmpty() && p.explicit
                    && (s.kind != Source.Kind.LOCAL || new File(s.location).exists());
            requests.add(new Resolver.Request(s, null, p.explicit, update, !update, null));
        }
        List<Resolver.Candidate> installed = new ArrayList<>();
        for (StateFile.Pkg p : old.packages) installed.add(r.installed(p));
        return r.solve(requests, installed);
    }

    private static String roleReplaced(String a, StateFile old, Resolver r, Resolver.Candidate c) throws PackageException {
        if (c == null || find(old, c.identity) != null && !(c.fromTooth() && !Resolver.isRoleVariant(c.source.variant))) return null;
        String variant = c.source.variant;
        boolean role = Resolver.isRoleVariant(variant);
        if (c.fromTooth() && !role) {
            StateFile.Pkg same = find(old, c.identity);
            String client = Resolver.roleOf(variant);
            if (same != null && Source.isVariant(client) && r.installed(same).origin() == Resolver.Origin.PACKAGE_FILE
                    && c.manifest.entry(client, r.side, r.platform) != null) {
                String want = c.source.withVariant(client).identity(c.manifest.id);
                throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, a, "Cannot use " + a + ": " + c.identity
                        + " " + c.version() + " is read from a tooth.json, which keeps its client build in " + want
                        + ", while the installed " + same.identity() + " is read from a lip.toml. Request " + want + " instead.",
                        null, PackageException.RoleFailure.CLIENT_BUILD_IN_ROLE_VARIANT);
            }
            return null;
        }

        String other;
        Resolver.Origin want;
        if (!c.fromTooth() && !role && c.origin() == Resolver.Origin.PACKAGE_FILE) {
            other = Resolver.roleOf(variant);
            want = Resolver.Origin.TOOTH_JSON;
        } else if (c.fromTooth() && role) {
            other = Resolver.roleCanonical(variant);
            want = Resolver.Origin.PACKAGE_FILE;
        } else {
            return null;
        }
        if (!other.isEmpty() && !Source.isVariant(other)) return null;
        StateFile.Pkg p = find(old, other.isEmpty() ? c.manifest.id : c.manifest.id + "#" + other);
        return p != null && r.installed(p).origin() == want ? p.identity() : null;
    }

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

    StateFile loadState(Git git) throws PackageException {
        return load(git);
    }

    private StateFile load(Git git) throws PackageException {
        File state = new File(root, StateFile.PATH), lock = new File(root, TOOTH_LOCK);
        try {
            if (state.exists()) return StateFile.parse(Files.readAllBytes(state.toPath()));
            return lock.isFile() ? migrate(Files.readAllBytes(lock.toPath()), git) : null;
        } catch (IOException e) {
            throw Journal.io("Cannot read the state of the workspace", e);
        }
    }

    private StateFile migrate(byte[] data, Git git) throws PackageException {
        List<JsonObject> members = new ArrayList<>();
        try {
            JsonObject o = TextFormats.parseJson(data).getAsJsonObject();
            if (!Manifest.isNumber(o.get("format_version"), 3) || Manifest.array(o, "packages") == null) return null;
            for (JsonElement e : Manifest.array(o, "packages")) {
                JsonObject m = e.getAsJsonObject();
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
                manifest = Manifest.read(null, m.get("manifest").toString().getBytes(StandardCharsets.UTF_8), side, devicePlatform, null);
            } catch (PackageException e) {
                continue;
            }
            Manifest.Entry entry = manifest.entry(variant, side, devicePlatform);
            if (entry == null) continue;
            String ref = variant.isEmpty() ? manifest.id : manifest.id + "#" + variant, commit = null;
            if (git != null) {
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
        return new StateFile(side, devicePlatform, ordered);
    }

    static final class State {
        private final String side, platform;
        private final List<InstalledPackage> packages;

        public String side() { return side; }
        public String platform() { return platform; }
        public List<InstalledPackage> packages() { return packages; }

        State(StateFile s) {
            side = s.side;
            platform = s.platform;
            List<InstalledPackage> list = new ArrayList<>();
            for (StateFile.Pkg p : s.packages) list.add(new InstalledPackage(p, s.side, s.platform));
            packages = Collections.unmodifiableList(list);
        }

        public static State parse(byte[] stateJson) throws PackageException {
            return new State(StateFile.parse(stateJson));
        }
    }
}
