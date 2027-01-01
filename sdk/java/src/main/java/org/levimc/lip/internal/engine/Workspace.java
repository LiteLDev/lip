package org.levimc.lip.internal.engine;

import org.levimc.lip.ArchiveReader;
import org.levimc.lip.AssetFinalizeRequest;
import org.levimc.lip.AssetHandler;
import org.levimc.lip.AssetPlanRequest;
import org.levimc.lip.AssetPlanResult;
import org.levimc.lip.Cancel;
import org.levimc.lip.CommandRunner;
import org.levimc.lip.FileWrite;
import org.levimc.lip.LipException;
import org.levimc.lip.PackageAssetState;
import org.levimc.lip.PlannedWrite;
import org.levimc.lip.ProgressStage;
import org.levimc.lip.ProgressUnit;
import org.levimc.lip.Reporter;
import org.levimc.lip.internal.toml.TextFormats;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;

import java.io.ByteArrayInputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.NoSuchFileException;
import java.nio.file.Path;
import java.nio.file.LinkOption;
import java.nio.file.StandardCopyOption;
import java.nio.file.attribute.BasicFileAttributes;
import java.nio.file.attribute.PosixFilePermission;
import java.nio.file.attribute.PosixFilePermissions;
import java.security.DigestInputStream;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;

/**
 * The steps of installing and uninstalling packages (workspace 2, 4). Runs twice per non-dryRun operation:
 * first as an early validation pass on a simulated workspace (no journal, no hooks, no finalizeAssets),
 * then on disk through the {@link Journal} with {@link AssetHandler#finalizeAssets} before commit.
 * Built-in asset types are ONLY "self" and "zip"; all other asset types delegate to {@link AssetHandler}.
 */
final class Workspace {
    private static final int NONE = 0, FILE = 1, DIR = 2;

    private final File root;
    private final String platform;
    /** Null while planning / dryRun. */
    private final Journal journal;
    private final boolean runHooks;
    private CommandRunner runner;
    private String appName;
    private final AssetHandler assetHandler;
    private final Set<String> protectedDirs;
    private final Set<String> protectedDirsLower;
    /** Cached AssetPlanResult entries shared between planning pass and execution pass. */
    private final Map<String, AssetPlanResult> planCache;
    private final Set<String> skipInstallHooks = new HashSet<>(), skipUninstallHooks = new HashSet<>();
    private final Cancel cancel;
    private final Reporter listener;
    /**
     * Owned path to the identities of the packages that own it, in installation order: the last is its active owner.
     */
    private Map<String, List<String>> owners;
    private boolean ownersChanged;
    /** Packages uninstalled by replay before the owners were needed. */
    private final List<StateFile.Pkg> released = new ArrayList<>();
    private final List<StateFile.Pkg> installed;
    private final Map<String, Set<String>> overridable = new HashMap<>();
    private final Map<String, JsonArray> overrides = new HashMap<>();
    /** Per-package asset_data returned by AssetHandler.planInstall (keyed by lowercase identity). */
    private final Map<String, Map<String, String>> installedAssetData = new LinkedHashMap<>();
    /** Package asset states for finalizeAssets. */
    private final List<PackageAssetState> installedStates = new ArrayList<>();
    private final List<PackageAssetState> uninstalledStates = new ArrayList<>();
    /** Planning: what the earlier steps made of a path (it overrides the disk). */
    private final Map<String, Integer> simulated = new HashMap<>();
    /** Planning: the names below each directory that {@link #simulated} holds. */
    private final Map<String, Set<String>> simulatedChildren = new HashMap<>();
    /** What the disk holds at the directories above the paths looked at, until a hook command runs. */
    private final Map<String, Integer> parents = new HashMap<>();
    /** The directories already recorded for deletion at completion. */
    private final Set<String> emptied = new HashSet<>();
    /** Planning: what each uninstallation did, by package; execution: what the planning pass found. */
    private Map<String, List<Removal>> removals = new HashMap<>();
    private List<Removal> recording;
    private boolean hookRan;
    /** Writes decided but not yet made, in order; made together before anything looks at them. */
    private final List<String> pendingPaths = new ArrayList<>();
    private final List<Journal.Content> pending = new ArrayList<>();
    private final Set<String> pendingKeys = new HashSet<>(), pendingParents = new HashSet<>();
    private static final int BATCH = 256;

    Workspace(File root, String platform, List<StateFile.Pkg> installed, Journal journal, boolean runHooks,
              Cancel cancel, Reporter listener, List<String> protectedDirs, AssetHandler assetHandler,
              Map<String, AssetPlanResult> planCache) {
        this.root = root;
        this.platform = platform == null ? "" : platform;
        this.journal = journal;
        this.runHooks = runHooks && journal != null;
        this.cancel = cancel;
        this.listener = listener;
        this.assetHandler = assetHandler;
        this.planCache = planCache == null ? new HashMap<String, AssetPlanResult>() : planCache;
        Set<String> pd = new HashSet<>();
        Set<String> pdLow = new HashSet<>();
        if (protectedDirs != null) {
            for (String d : protectedDirs) {
                if (d == null) continue;
                String s = d.trim();
                while (s.startsWith("/")) s = s.substring(1);
                while (s.endsWith("/")) s = s.substring(0, s.length() - 1);
                if (!s.isEmpty()) {
                    pd.add(s);
                    pdLow.add(Resolver.key(s));
                }
            }
        }
        this.protectedDirs = pd;
        this.protectedDirsLower = pdLow;
        this.installed = installed;
    }

    private Map<String, List<String>> owners() {
        if (owners == null) {
            owners = new HashMap<>();
            for (StateFile.Pkg p : installed) {
                String identity = p.identity(), key = Resolver.key(identity);
                for (String f : p.files) addOwner(f, identity, key);
            }
            for (StateFile.Pkg p : released) {
                String key = Resolver.key(p.identity());
                for (String f : p.files) releaseOwner(f, key);
            }
            released.clear();
        }
        return owners;
    }

    /** One step of an uninstallation, as the planning pass decided it. */
    private static final class Removal {
        final String path;
        final StateFile.Override restore;
        final boolean directory;

        Removal(String path, StateFile.Override restore, boolean directory) {
            this.path = path;
            this.restore = restore;
            this.directory = directory;
        }
    }

    /**
     * Takes over what the planning pass {@code planned} of the same steps found: its uninstallations are carried out
     * as planned for as long as no hook command ran.
     */
    void replay(Workspace planned) {
        removals = planned.removals;
        parents.putAll(planned.parents);
        if (!planned.ownersChanged && planned.owners != null) owners = planned.owners;
    }

    boolean planning() {
        return journal == null;
    }

    private boolean isWindowsPlatform() {
        return platform.toLowerCase(Locale.ROOT).startsWith("win");
    }

    private boolean isProtectedDir(String path) {
        if (protectedDirs.isEmpty()) return false;
        return isWindowsPlatform() ? protectedDirsLower.contains(Resolver.key(path)) : protectedDirs.contains(path);
    }

    void overridable(Map<String, Set<String>> byPackage) {
        overridable.putAll(byPackage);
    }

    JsonArray overridesOf(String key) {
        JsonArray a = overrides.get(key);
        return a == null || a.size() == 0 ? null : a.deepCopy();
    }

    Map<String, String> assetDataOf(String key) {
        Map<String, String> m = installedAssetData.get(key);
        return m == null || m.isEmpty() ? null : Collections.unmodifiableMap(new LinkedHashMap<>(m));
    }

    /** {@code appName} names the host when it runs no commands. */
    void commandRunner(CommandRunner runner, String appName) {
        this.runner = runner;
        this.appName = appName;
    }

    void skipHooks(Set<String> install, Set<String> uninstall) {
        skipInstallHooks.addAll(install);
        skipUninstallHooks.addAll(uninstall);
    }

    /** Uninstalls an installed package (workspace 4). */
    void uninstall(StateFile.Pkg p, Manifest.Entry e) throws PackageException {
        String identity = p.identity(), me = Resolver.key(identity), bar = "remove:" + identity;
        uninstalledStates.add(new PackageAssetState(identity, p.files, e.assetTypes(), p.assetData));
        boolean uninstallHooks = !skipUninstallHooks.contains(me);
        if (uninstallHooks) hooks(e.preUninstall, identity, "pre_uninstall");
        List<Removal> planned = journal != null && !hookRan ? removals.get(me) : null;
        if (planned != null) {
            if (owners != null) for (String f : p.files) releaseOwner(f, me);
            else released.add(p);
            int done = 0;
            for (Removal x : planned) {
                PackageException.checkCancel(cancel);
                if (done < p.files.size()) {
                    Http.progress(listener, bar, ProgressStage.REMOVE, identity, ProgressUnit.FILES, done++, p.files.size(), false);
                }
                if (x.restore != null) restore(identity, x.restore);
                else if (x.directory) deleteOnCommit(x.path);
                else if (Files.exists(Journal.resolve(root, x.path).toPath(), LinkOption.NOFOLLOW_LINKS)) delete(x.path);
            }
            for (; done < p.files.size(); done++) {
                Http.progress(listener, bar, ProgressStage.REMOVE, identity, ProgressUnit.FILES, done, p.files.size(), false);
            }
        } else {
            if (journal == null) removals.put(me, recording = new ArrayList<>());
            remove(p, e, identity, me, bar);
            recording = null;
        }
        Http.progress(listener, bar, ProgressStage.REMOVE, identity, ProgressUnit.FILES, p.files.size(), p.files.size(), true);
        if (uninstallHooks) hooks(e.postUninstall, identity, "post_uninstall");
    }

    private void remove(StateFile.Pkg p, Manifest.Entry e, String identity, String me, String bar) throws PackageException {
        Map<String, StateFile.Override> overridden = new HashMap<>();
        for (StateFile.Override o : p.overrides()) overridden.put(o.path, o);
        Set<String> mine = new HashSet<>();
        for (String f : p.files) {
            String active = ownerOf(f);
            if (active == null || active.equals(identity) || Resolver.key(active).equals(me)) mine.add(f);
            releaseOwner(f, me);
        }
        int done = 0;
        for (String f : p.files) {
            PackageException.checkCancel(cancel);
            Http.progress(listener, bar, ProgressStage.REMOVE, identity, ProgressUnit.FILES, done++, p.files.size(), false);
            if (!mine.contains(f) || matchesAny(e.preserve, f)) continue;
            StateFile.Override o = overridden.get(f);
            if (o != null) {
                if (recording != null) recording.add(new Removal(f, o, false));
                restore(identity, o);
            } else if (kind(f) == FILE) {
                if (recording != null) recording.add(new Removal(f, null, false));
                delete(f);
            }
        }
        for (String glob : e.purge) {
            String[] segs = (glob.endsWith("/") ? glob.substring(0, glob.length() - 1) : glob).split("/");
            int literal = 0;
            while (literal < segs.length - 1 && !Glob.hasMeta(segs[literal])) literal++;
            String base = String.join("/", Arrays.asList(segs).subList(0, literal));
            int depth = glob.contains("**") ? Integer.MAX_VALUE : segs.length - literal;
            if (base.isEmpty() || kind(base) == DIR) purge(glob, base, depth);
        }
    }

    /** Deletes the paths below {@code dir} that match {@code glob} exactly, {@code depth} levels down. */
    private void purge(String glob, String dir, int depth) throws PackageException {
        for (String name : list(dir)) {
            String path = dir.isEmpty() ? name : dir + "/" + name;
            boolean isDir = kind(path) == DIR;
            if (Resolver.key(path).equals(Journal.DIR)) continue;
            boolean match = !isProtectedDir(path) && (glob.endsWith("/")
                    ? isDir && Glob.matches(glob.substring(0, glob.length() - 1), path)
                    : !isDir && Glob.matches(glob, path));
            if (match) deleteAll(path, isDir);
            else if (isDir && depth > 1) purge(glob, path, depth - 1);
        }
    }

    /** Deletes a file, or a directory with everything below it, sparing files that packages own and protected dirs. */
    private void deleteAll(String path, boolean isDir) throws PackageException {
        PackageException.checkCancel(cancel);
        if (!isDir) {
            if (!owners().containsKey(path)) {
                if (recording != null) recording.add(new Removal(path, null, false));
                delete(path);
            }
            return;
        }
        if (isProtectedDir(path)) return;
        for (String name : list(path)) deleteAll(path + "/" + name, kind(path + "/" + name) == DIR);
        if (recording != null) recording.add(new Removal(path, null, true));
        deleteOnCommit(path);
    }

    private void createParents(String path) throws PackageException {
        for (int i = path.indexOf('/'); i >= 0; i = path.indexOf('/', i + 1)) {
            String parent = path.substring(0, i);
            if (kind(parent) == NONE) mkdir(parent);
        }
    }

    private static final class WriteOp {
        final Archive archive;
        final ArchiveReader reader;
        final String sourceKey;
        final byte[] content;
        final boolean owned;
        final boolean skipIfExists;

        WriteOp(Archive archive, ArchiveReader reader, String sourceKey, byte[] content, boolean owned, boolean skipIfExists) {
            this.archive = archive;
            this.reader = reader;
            this.sourceKey = sourceKey;
            this.content = content;
            this.owned = owned;
            this.skipIfExists = skipIfExists;
        }
    }

    /** Installs a package (workspace 4); returns the files it owns, in the order written. */
    List<String> install(Resolver r, Resolver.Candidate c) throws PackageException {
        String me = Resolver.key(c.identity);
        Manifest.Entry e = c.entry;
        Map<String, WriteOp> writes = new LinkedHashMap<>();
        Map<String, String> pkgAssetData = new LinkedHashMap<>();

        for (int ai = 0; ai < e.assets.size(); ai++) {
            Manifest.Asset a = e.assets.get(ai);
            if (!a.isBuiltIn()) {
                if (assetHandler == null || !assetHandler.handles(a.type)) {
                    throw new PackageException(PackageException.Kind.UNSUPPORTED_ASSET, c.source.toString(),
                            "Cannot install " + c.identity + ": asset type \"" + a.type
                                    + "\" is not built into the core SDK and no AssetHandler handles it");
                }
                Archive archive = r.asset(c, a);
                String cacheKey = me + "\0" + ai;
                AssetPlanResult res = planCache.get(cacheKey);
                if (res == null) {
                    String assetHint = a.embedded() ? a.src : (a.urls.isEmpty() ? "" : a.urls.get(0));
                    String existingState = pkgAssetData.get(a.type);
                    AssetPlanRequest req = new AssetPlanRequest(root, c.identity, c.version(), a.type, assetHint,
                            archive.asReader(), existingState);
                    try {
                        res = assetHandler.planInstall(req, cancel);
                    } catch (LipException ex) {
                        throw PackageException.fromHost("AssetHandler.planInstall failed for " + c.identity, ex);
                    }
                    if (res == null) res = new AssetPlanResult(Collections.<PlannedWrite>emptyList(), null);
                    planCache.put(cacheKey, res);
                }
                if (res.state() != null) {
                    JsonElement parsed;
                    try {
                        parsed = TextFormats.parseJson(res.state().getBytes(StandardCharsets.UTF_8));
                    } catch (IllegalArgumentException ex) {
                        throw new PackageException(PackageException.Kind.IO, c.source.toString(),
                                "AssetHandler returned invalid JSON state for " + a.type + ": " + ex.getMessage(), ex);
                    }
                    if (!parsed.isJsonObject()) {
                        throw new PackageException(PackageException.Kind.IO, c.source.toString(),
                                "AssetHandler state for " + a.type + " must be a JSON object");
                    }
                    pkgAssetData.put(a.type, parsed.toString());
                }
                for (PlannedWrite pw : res.writes()) {
                    if (pw == null) continue;
                    ArchiveReader srcReader = pw.sourceArchive();
                    Archive unwrapped = srcReader instanceof Archive.ReaderView
                            ? ((Archive.ReaderView) srcReader).delegate : null;
                    if (srcReader != null && unwrapped == null) r.hold(srcReader);
                    putWrite(writes, pw.dest(), new WriteOp(unwrapped, unwrapped == null ? srcReader : null,
                            pw.sourceKey(), pw.content(), pw.owned(), pw.skipIfExists()));
                }
                continue;
            }
            // Built-in: "self" and "zip"
            Archive archive = r.asset(c, a);
            List<String> files = new ArrayList<>(archive.files());
            if (a.type.equals("self")) files.remove(c.manifest.packageFile);
            for (Manifest.Place pl : a.place) {
                String prefix = pl.src;
                if (pl.form == Manifest.Place.Form.GLOB) {
                    String[] segs = pl.src.split("/");
                    StringBuilder b = new StringBuilder();
                    for (int i = 0; i < segs.length - 1 && !Glob.hasMeta(segs[i]); i++) b.append(segs[i]).append('/');
                    prefix = b.toString();
                }
                int n = 0;
                for (String f : files) {
                    if (!hits(pl, f)) continue;
                    n++;
                    String dest = pl.form == Manifest.Place.Form.FILE ? pl.dest : pl.dest + f.substring(prefix.length());
                    putWrite(writes, dest, new WriteOp(archive, null, f, null, true, false));
                }
                if (n == 0 && pl.form != Manifest.Place.Form.GLOB) {
                    throw new PackageException(PackageException.Kind.INVALID_PACKAGE, c.source.toString(),
                            "The " + a.type + " asset of " + c.identity + " has no file " + (pl.form == Manifest.Place.Form.FILE
                                    ? "'" + pl.src + "'" : "below '" + pl.src + "'"));
                }
            }
        }

        boolean installHooks = !skipInstallHooks.contains(me);
        if (installHooks) hooks(e.preInstall, c.identity, "pre_install");
        List<String> owned = new ArrayList<>();
        overrides.remove(me);
        int writtenCount = 0;
        List<WriteOp> toCheck = new ArrayList<>();
        boolean batching = journal != null && writes.size() > 1;
        for (Map.Entry<String, WriteOp> entry : writes.entrySet()) {
            PackageException.checkCancel(cancel);
            Http.progress(listener, "place:" + c.identity, ProgressStage.PLACE, c.identity, ProgressUnit.FILES, writtenCount++, writes.size(), false);
            String dest = entry.getKey();
            WriteOp op = entry.getValue();
            boolean later = batching && (op.archive != null ? op.archive.concurrentReads() : op.reader == null);
            if (!pending.isEmpty() && (!later || pending.size() >= BATCH || overlaps(dest))) flush();
            String overridden = checkWrite(dest, op.owned ? c.identity : null);
            boolean exists = kind(dest) == FILE;
            if (op.skipIfExists && exists) continue;
            if (overridden == null && exists && op.owned && matchesAny(e.preserve, dest)) continue;
            if (overridden != null && exists) {
                flush();
                saveOverride(c.identity, dest, overridden);
            }
            createParents(dest);
            if (journal == null) toCheck.add(op);
            if (later) defer(dest, op);
            else writeOp(dest, op);
            if (!op.owned) continue;
            addOwner(dest, c.identity);
            owned.add(dest);
        }
        flush();
        validate(toCheck);
        if (!pkgAssetData.isEmpty()) installedAssetData.put(me, pkgAssetData);
        installedStates.add(new PackageAssetState(c.identity, owned, e.assetTypes(),
                pkgAssetData.isEmpty() ? null : pkgAssetData));
        Http.progress(listener, "place:" + c.identity, ProgressStage.PLACE, c.identity, ProgressUnit.FILES, writes.size(), writes.size(), true);
        if (installHooks) hooks(e.postInstall, c.identity, "post_install");
        return owned;
    }

    private static boolean hits(Manifest.Place pl, String f) {
        return pl.form == Manifest.Place.Form.FILE ? f.equals(pl.src)
                : pl.form == Manifest.Place.Form.DIRECTORY ? f.startsWith(pl.src) : Glob.matches(pl.src, f);
    }

    /** The files of {@code archive} that the built-in asset {@code a} places. */
    static Set<String> placed(Archive archive, Resolver.Candidate c, Manifest.Asset a) {
        Set<String> out = new LinkedHashSet<>();
        for (Manifest.Place pl : a.place) {
            for (String f : archive.files()) {
                if (a.type.equals("self") && f.equals(c.manifest.packageFile)) continue;
                if (hits(pl, f)) out.add(f);
            }
        }
        return out;
    }

    /** Checks, several at a time, that the files to write can be extracted whole. */
    private void validate(java.util.Collection<WriteOp> writes) throws PackageException {
        List<Parallel.Task> tasks = new ArrayList<>();
        for (WriteOp op : writes) {
            if (op.archive == null || !op.archive.checkable(op.sourceKey)) continue;
            tasks.add(() -> {
                try {
                    op.archive.check(op.sourceKey);
                } catch (IOException e) {
                    throw Journal.io("Cannot extract " + op.sourceKey + " of an archive", e);
                }
            });
        }
        Parallel.each(tasks, cancel);
    }

    /** Whether {@code dest} may be the same file as a pending write, or lie above or below one. */
    private boolean overlaps(String dest) {
        String k = Resolver.key(dest);
        if (pendingKeys.contains(k) || pendingParents.contains(k)) return true;
        for (int i = k.indexOf('/'); i >= 0; i = k.indexOf('/', i + 1)) if (pendingKeys.contains(k.substring(0, i))) return true;
        return false;
    }

    private void defer(String path, WriteOp op) {
        String k = Resolver.key(path);
        pendingKeys.add(k);
        for (int i = k.lastIndexOf('/'); i > 0 && pendingParents.add(k.substring(0, i)); i = k.lastIndexOf('/', i - 1)) {
            // every directory above
        }
        pendingPaths.add(path);
        if (op.archive != null) {
            pending.add(() -> {
                try {
                    return op.archive.open(op.sourceKey);
                } catch (IOException e) {
                    throw Journal.io("Cannot read " + op.sourceKey + " of an archive", e);
                }
            });
        } else {
            pending.add(() -> new ByteArrayInputStream(op.content == null ? new byte[0] : op.content));
        }
    }

    /** Makes the pending writes. */
    private void flush() throws PackageException {
        if (pending.isEmpty()) return;
        try {
            if (pending.size() == 1) {
                try {
                    journal.writeFile(pendingPaths.get(0), pending.get(0).open());
                } catch (IOException e) {
                    throw Journal.io("Cannot write " + pendingPaths.get(0), e);
                }
            } else {
                journal.writeFiles(pendingPaths, pending, cancel);
            }
        } finally {
            pending.clear();
            pendingPaths.clear();
            pendingKeys.clear();
            pendingParents.clear();
        }
    }

    /**
     * Runs {@link AssetHandler#finalizeAssets} once inside the active transaction before commit (never on dryRun).
     * Returned {@link FileWrite} entries are written through the journal so any failure rolls back the transaction.
     */
    void finalizeAssets() throws PackageException {
        if (journal == null || assetHandler == null) return;
        if (installedStates.isEmpty() && uninstalledStates.isEmpty()) return;
        List<FileWrite> writes;
        try {
            writes = assetHandler.finalizeAssets(
                    new AssetFinalizeRequest(root, installedStates, uninstalledStates), cancel);
        } catch (LipException e) {
            throw PackageException.fromHost("AssetHandler.finalizeAssets failed", e);
        }
        if (writes == null || writes.isEmpty()) return;
        for (FileWrite fw : writes) {
            if (fw == null) continue;
            PackageException.checkCancel(cancel);
            String dest = normalizeDest(fw.path());
            if (dest.isEmpty()) throw conflict("AssetHandler.finalizeAssets returned an empty path");
            checkWrite(dest, null);
            createParents(dest);
            journal.writeFile(dest, new ByteArrayInputStream(fw.content()));
        }
    }

    /** Normalizes a destination path (drops '.' and empty segments); rejects absolute/backslash/'..' paths via checkWrite. */
    private static String normalizeDest(String dest) throws PackageException {
        if (dest == null || dest.isEmpty()) return "";
        if (dest.startsWith("/") || dest.indexOf('\\') >= 0 || dest.indexOf('\0') >= 0) {
            throw conflict("A package cannot write " + dest);
        }
        StringBuilder b = new StringBuilder();
        for (String s : dest.split("/", -1)) {
            if (s.equals("..")) throw conflict("A package cannot write " + dest);
            if (!s.isEmpty() && !s.equals(".")) b.append(b.length() == 0 ? "" : "/").append(s);
        }
        return b.toString();
    }

    private static void putWrite(Map<String, WriteOp> writes, String rawDest, WriteOp op) throws PackageException {
        String dest = normalizeDest(rawDest);
        if (dest.isEmpty()) return;
        writes.remove(dest);
        writes.put(dest, op);
    }

    private String checkWrite(String dest, String me) throws PackageException {
        String low = Resolver.key(dest);
        if (low.equals(Journal.DIR) || low.startsWith(Journal.DIR + "/")) throw conflict("A package cannot write " + dest);
        if (!Journal.isSafe(dest)) throw conflict("A package cannot write " + dest);
        if (windows() || isWindowsPlatform()) {
            for (String seg : dest.split("/")) {
                if (!seg.equals(".") && (seg.indexOf(':') >= 0 || seg.endsWith(".") || seg.endsWith(" "))) {
                    throw conflict("Invalid path segment on Windows: " + dest);
                }
            }
        }
        String owner = ownerOf(dest), overridden = null;
        if (owner != null && me != null && !Resolver.key(owner).equals(Resolver.key(me))) {
            Set<String> may = overridable.get(Resolver.key(me));
            if (may == null || !may.contains(Resolver.key(owner))) {
                throw conflict(me + " cannot write " + dest + ", which is owned by " + owner + ": uninstall " + owner
                        + " first, or ask the authors of the packages to resolve the conflict");
            }
            overridden = owner;
        }
        if (kind(dest) == DIR) throw conflict(dest + " is a directory in the workspace");
        for (int i = dest.indexOf('/'); i >= 0; i = dest.indexOf('/', i + 1)) {
            if (kind(dest.substring(0, i)) == FILE) throw conflict(dest.substring(0, i) + " is not a directory in the workspace");
        }
        return overridden;
    }

    private String ownerOf(String path) {
        List<String> stack = owners().get(path);
        return stack == null ? null : stack.get(stack.size() - 1);
    }

    private void addOwner(String path, String identity) {
        owners();
        ownersChanged = true;
        addOwner(path, identity, Resolver.key(identity));
    }

    private void addOwner(String path, String identity, String key) {
        List<String> stack = owners.get(path);
        if (stack == null) {
            owners.put(path, stack = new ArrayList<>(1));
        } else {
            stack.removeIf(o -> Resolver.key(o).equals(key));
        }
        stack.add(identity);
    }

    private void releaseOwner(String path, String key) {
        Map<String, List<String>> owners = owners();
        List<String> stack = owners.get(path);
        if (stack == null) return;
        ownersChanged = true;
        if (stack.size() == 1) {
            if (Resolver.key(stack.get(0)).equals(key)) owners.remove(path);
            return;
        }
        stack.removeIf(o -> Resolver.key(o).equals(key));
        if (stack.isEmpty()) owners.remove(path);
    }

    static final String OVERRIDES = Journal.DIR + "/overrides";

    private static boolean windows() {
        return File.separatorChar == '\\';
    }

    private void saveOverride(String identity, String path, String owner) throws PackageException {
        if (journal == null) return;
        listener.info(identity + " overrides " + path + " of " + owner);
        File file = Journal.resolve(root, path), dir = new File(root, OVERRIDES);
        String hash;
        boolean executable = false;
        File tmp = null;
        try {
            if (!dir.isDirectory() && !dir.mkdirs()) throw new IOException("cannot create " + dir);
            tmp = File.createTempFile(".override", ".tmp", dir);
            MessageDigest sha;
            try {
                sha = MessageDigest.getInstance("SHA-256");
            } catch (NoSuchAlgorithmException e) {
                throw new IOException(e);
            }
            try (InputStream in = new DigestInputStream(Files.newInputStream(file.toPath()), sha)) {
                Files.copy(in, tmp.toPath(), StandardCopyOption.REPLACE_EXISTING);
            }
            StringBuilder b = new StringBuilder();
            for (byte x : sha.digest()) b.append(String.format(Locale.ROOT, "%02x", x));
            hash = b.toString();
            if (!windows()) {
                try {
                    executable = Files.getPosixFilePermissions(file.toPath()).contains(PosixFilePermission.OWNER_EXECUTE);
                } catch (UnsupportedOperationException ignored) {
                }
            }
            File backup = new File(dir, hash);
            if (backup.isFile() && Arrays.equals(Files.readAllBytes(backup.toPath()), Files.readAllBytes(tmp.toPath()))) {
                Files.delete(tmp.toPath());
            } else {
                Files.move(tmp.toPath(), backup.toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
            }
            tmp = null;
        } catch (IOException e) {
            throw Journal.io("Cannot install " + identity + ": cannot save a copy of " + path + ", which it overrides", e);
        } finally {
            if (tmp != null) tmp.delete();
        }
        JsonArray list = overrides.computeIfAbsent(Resolver.key(identity), k -> new JsonArray());
        for (int i = list.size() - 1; i >= 0; i--) {
            if (list.get(i).getAsJsonObject().get("path").getAsString().equals(path)) list.remove(i);
        }
        list.add(new StateFile.Override(path, owner, hash, executable).toJson());
    }

    private void restore(String identity, StateFile.Override o) throws PackageException {
        File backup = new File(new File(root, OVERRIDES), o.backup);
        if (!SHA256.matcher(o.backup).matches() || !backup.isFile()) {
            listener.warning("The saved copy of " + o.path + " of " + o.owner + " is missing; deleting the file of "
                    + identity + " instead");
            if (kind(o.path) == FILE) delete(o.path);
            return;
        }
        if (kind(o.path) == DIR) throw conflict(o.path + " is a directory in the workspace");
        createParents(o.path);
        if (journal == null) {
            simulate(o.path, FILE);
            return;
        }
        try {
            journal.writeFile(o.path, Files.newInputStream(backup.toPath()));
        } catch (IOException e) {
            throw Journal.io("Cannot uninstall " + identity + ": cannot restore " + o.path, e);
        }
        if (!windows()) {
            Set<PosixFilePermission> mode = PosixFilePermissions.fromString(o.executable ? "rwxr-xr-x" : "rw-r--r--");
            try {
                Files.setPosixFilePermissions(Journal.resolve(root, o.path).toPath(), mode);
            } catch (IOException | UnsupportedOperationException e) {
                listener.warning("Cannot set the mode of " + o.path + ": " + e);
            }
        }
    }

    private static final java.util.regex.Pattern SHA256 = java.util.regex.Pattern.compile("[0-9a-f]{64}");

    static void pruneOverrides(File root, StateFile state, Reporter listener) {
        File dir = new File(root, OVERRIDES);
        String[] names = dir.list();
        if (names == null) return;
        Set<String> referenced = new HashSet<>();
        if (state != null) {
            for (StateFile.Pkg p : state.packages) for (StateFile.Override o : p.overrides()) referenced.add(Resolver.key(o.backup));
        }
        int left = 0;
        for (String name : names) {
            File f = new File(dir, name);
            if (f.isDirectory() || referenced.contains(Resolver.key(name))) {
                left++;
            } else if (!f.delete()) {
                left++;
                listener.warning("Cannot delete the copy of an overridden file " + f);
            }
        }
        if (left == 0 && !dir.delete() && dir.exists()) listener.warning("Cannot delete " + dir);
    }

    private static PackageException conflict(String message) {
        return new PackageException(PackageException.Kind.CONFLICT, null, message);
    }

    static boolean matchesAny(List<String> globs, String path) {
        for (String g : globs) if (Glob.matches(g, path)) return true;
        return false;
    }

    private int kind(String path) {
        Integer k = simulated.get(path);
        if (k != null) return k;
        k = parents.get(path);
        if (k != null) return k;
        int slash = path.lastIndexOf('/');
        if (slash > 0 && parentKind(path.substring(0, slash)) != DIR) return NONE;
        return onDisk(path);
    }

    private int parentKind(String dir) {
        Integer k = simulated.get(dir);
        if (k != null) return k;
        k = parents.get(dir);
        if (k == null) parents.put(dir, k = kind(dir));
        return k;
    }

    private int onDisk(String path) {
        Path f = Journal.resolve(root, path).toPath();
        try {
            return Files.readAttributes(f, BasicFileAttributes.class, LinkOption.NOFOLLOW_LINKS)
                    .isDirectory() ? DIR : FILE;
        } catch (NoSuchFileException e) {
            return NONE;
        } catch (IOException e) {
            return Files.isDirectory(f, LinkOption.NOFOLLOW_LINKS) ? DIR : Files.exists(f, LinkOption.NOFOLLOW_LINKS) ? FILE : NONE;
        }
    }

    private void simulate(String path, int kind) {
        if (simulated.put(path, kind) != null) return;
        int slash = path.lastIndexOf('/');
        simulatedChildren.computeIfAbsent(slash < 0 ? "" : path.substring(0, slash), d -> new LinkedHashSet<>())
                .add(path.substring(slash + 1));
    }

    private List<String> list(String dir) {
        Set<String> names = new HashSet<>();
        String[] onDisk = dir.isEmpty() || kind(dir) == DIR ? Journal.resolve(root, dir).list() : null;
        if (onDisk != null) names.addAll(Arrays.asList(onDisk));
        Set<String> changed = simulatedChildren.get(dir);
        if (changed != null) names.addAll(changed);
        String prefix = dir.isEmpty() ? "" : dir + "/";
        List<String> out = new ArrayList<>(names.size());
        for (String n : names) if (kind(prefix + n) != NONE) out.add(n);
        out.sort(null);
        return out;
    }

    private void mkdir(String path) throws PackageException {
        if (journal == null) {
            simulate(path, DIR);
        } else {
            journal.createDirectory(path);
            parents.put(path, DIR);
        }
    }

    private void writeOp(String path, WriteOp op) throws PackageException {
        if (journal == null) {
            simulate(path, FILE);
            return;
        }
        if (op.archive != null) {
            try {
                journal.writeFile(path, op.archive.open(op.sourceKey));
            } catch (IOException e) {
                throw Journal.io("Cannot read " + op.sourceKey + " of an archive", e);
            }
        } else if (op.reader != null) {
            InputStream data;
            try {
                data = Archive.hostStream(op.reader, op.sourceKey, cancel);
            } catch (LipException e) {
                throw PackageException.fromHost("Cannot read " + op.sourceKey + " from host archive", e);
            }
            journal.writeFile(path, data);
        } else {
            journal.writeFile(path, new ByteArrayInputStream(op.content == null ? new byte[0] : op.content));
        }
    }

    /** Deletes a file; directories above it, except protectedDirs, go when the operation completes if empty. */
    private void delete(String path) throws PackageException {
        if (!Journal.isSafe(path)) throw conflict("A package operation cannot delete " + path);
        if (journal == null) {
            simulate(path, NONE);
            return;
        }
        journal.deleteFile(path);
        parents.remove(path);
        if (path.indexOf('/') > 0) deleteOnCommit(path.substring(0, path.lastIndexOf('/')));
    }

    /** Records {@code dir} and the directories above it, except protectedDirs, for deletion at completion when empty. */
    private void deleteOnCommit(String dir) throws PackageException {
        for (int i = dir.length(); journal != null && i > 0; i = dir.lastIndexOf('/', i - 1)) {
            String d = dir.substring(0, i);
            if (!emptied.add(d)) return;
            if (!isProtectedDir(d)) journal.deleteDirectoryOnCommit(d);
        }
    }

    private void hooks(List<String> commands, String pkg, String member) throws PackageException {
        if (!runHooks || commands.isEmpty()) return;
        flush();
        hookRan = true;
        parents.clear();
        String bar = "script:" + pkg + ":" + member;
        for (int i = 0; i < commands.size(); i++) {
            String command = commands.get(i);
            PackageException.checkCancel(cancel);
            listener.info(pkg + " " + member + ": " + command);
            Http.progress(listener, bar, ProgressStage.SCRIPTS, pkg, ProgressUnit.COMMANDS, i, commands.size(), false);
            if (runner == null) {
                throw new PackageException(PackageException.Kind.HOOK_FAILED, pkg, "Cannot run the " + member
                        + " hook command of " + pkg + ": " + appName + " runs no commands");
            }
            int exit;
            try {
                exit = runner.run(root, command, Collections.<String, String>emptyMap(), listener, cancel);
            } catch (LipException e) {
                PackageException.checkCancel(cancel);
                throw new PackageException(PackageException.Kind.HOOK_FAILED, pkg, "A hook command of " + pkg + " failed: "
                        + e.getMessage(), e);
            }
            PackageException.checkCancel(cancel);
            if (exit != 0) {
                throw new PackageException(PackageException.Kind.HOOK_FAILED, pkg,
                        "The " + member + " hook command of " + pkg + " exited with " + exit + ": " + command);
            }
        }
        Http.progress(listener, bar, ProgressStage.SCRIPTS, pkg, ProgressUnit.COMMANDS, commands.size(),
                commands.size(), true);
    }
}
