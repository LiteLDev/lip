package org.levimc.lip.engine;

import com.google.gson.JsonElement;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.ProgressStage;
import org.levimc.lip.host.ProgressUnit;
import org.levimc.lip.host.ProvidedPackage;
import org.levimc.lip.host.ProvidedVersion;
import org.levimc.lip.host.SourceProvider;
import org.levimc.lip.host.SourceQuery;
import org.levimc.lip.internal.HostInternals;
import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.versions.GameVersion;

import java.io.Closeable;
import java.io.File;
import java.io.IOException;
import java.nio.file.Files;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.Comparator;
import java.util.Deque;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ConcurrentHashMap;

/**
 * Resolution for one operation (package 4): the candidates of a source for a range in the
 * environment, read lazily in their order and memoised; asset archives; and the solving
 * of workspace 3 (depth-first, earlier candidates first, installed packages kept when they still
 * fit) with the installation order of workspace 5. Close it to close the archives it opened.
 */
final class Resolver implements Closeable {
    final String side, platform;
    /** The game of the workspace as the host reports it (a build or version); null when there is none or not known. */
    final String game;
    /** The structured GameVersion of the workspace passed to SourceProvider queries; null when absent. */
    GameVersion gameVersion;
    /**
     * Whether the host can install the game (it has a GameProvider): a virtual dependency the game does not satisfy is
     * then a game to install, else a failure.
     */
    boolean gameInstallable;
    /** Whether dependencies are left out (the option noDependencies): only the requests are resolved. */
    boolean noDependencies;
    /**
     * Whether the role variants of client workspaces apply (lip-workspace(7), "Workspaces of the client", "Role
     * variants"): set by the engine for a client workspace whose host turned them on.
     */
    boolean roleVariants;
    /**
     * Whether the operation is an uninstall: it leaves the game alone, and a dependency is satisfied by the installed
     * package of its identity, whatever its source (lip-workspace(7), "Operations", "The game").
     */
    boolean uninstalling;
    /**
     * The game that a game request chooses, and its build hint: an installed package satisfies a dependency locally
     * only when this game satisfies its game dependencies (lip-workspace(7), "Installed packages"). Null when the
     * operation chooses none. A setup needs none of this: its resolver takes no package that does not fit its game.
     */
    String chosenGame, chosenHint = "";
    /** Whether {@link #solve} passed over an installed package that does not fit {@link #chosenGame}. */
    boolean passedOver;
    /** Cancellation token for host calls. */
    Cancel cancel;
    /** Optional host SourceProvider for third-party remote sources and unrecognized local paths. */
    SourceProvider sourceProvider;
    /** The candidates of the packages of the state file, by identity, commit and version: their origins are read once. */
    private final Map<String, Candidate> records = new HashMap<>();

    /** The member of a recorded package file that names the file it was read from (state.json(5)). */
    static final String READ_FROM = "x-levilauncher-read-from";

    /** Which file a package file was read from (lip-workspace(7), "Role variants", rule 4). */
    enum Origin { PACKAGE_FILE, TOOTH_JSON, UNREADABLE }

    static boolean isRoleVariant(String variant) {
        return !roleCanonical(variant).equals(variant);
    }

    static String roleCanonical(String variant) {
        if (variant.equals("client")) return "";
        if (variant.startsWith("client_") && Source.isVariant(variant.substring(7))) return variant.substring(7);
        return variant;
    }

    static String roleOf(String variant) {
        return variant.isEmpty() ? "client" : "client_" + variant;
    }

    final Http http;
    private final Git git;
    private final Memo memo;
    /** Whether closing this resolver releases what it read; else its operation does. */
    private boolean ownsMemo = true;
    private final Map<String, Object> refs;
    private final Map<String, Object> providedVersionLists;
    private final Map<String, Read> reads;
    private final Map<String, Candidates> resolved = new HashMap<>();
    private final Map<String, Archive> assets;
    /** Failures of downloads that {@link #prefetchAssets} met, by URL, for {@link #asset} to report in order. */
    private final Map<String, PackageException> assetFailures = new ConcurrentHashMap<>();
    /** The installed packages of the operation, by key. */
    private final Map<String, Candidate> present = new HashMap<>();
    private final Set<String> explored = new HashSet<>();

    /**
     * The build hint of the game of the workspace as the state file records it ("windows" or "linux" on a server);
     * "" when not known. A request of the game with another variant is not satisfied by it.
     */
    String gameHint = "";

    Resolver(String side, String platform, Http http) {
        this(side, platform, http, null);
    }

    Resolver(String side, String platform, Http http, String game) {
        this.side = side;
        this.platform = platform;
        this.game = game == null || game.trim().isEmpty() ? null : game.trim();
        this.http = http;
        this.git = new Git(http);
        this.memo = http.memo;
        this.refs = memo.refs;
        this.providedVersionLists = memo.providedVersions;
        this.reads = memo.reads;
        this.assets = memo.assets;
    }

    /** Leaves what this resolver reads to the operation, which releases it. */
    Resolver sharing() {
        ownsMemo = false;
        return this;
    }

    /** Tells which packages are installed before {@link #solve} is given them. */
    void present(Collection<Candidate> installed) {
        for (Candidate c : installed) present.put(c.key, c);
    }

    /** ASCII lowercase: how ids, identities, and dependency keys compare. */
    static String key(String s) {
        return s.toLowerCase(Locale.ROOT);
    }

    /** Whether a remote source location is handled by the host's {@link SourceProvider}. */
    boolean isProvidedSource(Source s) {
        return s.kind == Source.Kind.REPO && sourceProvider != null && sourceProvider.handlesLocation(s.location);
    }

    private SourceQuery queryFor(Source s) {
        return new SourceQuery(s.location, s.variant, side, platform, gameVersion);
    }

    /** A package with its selected entry (package 4). */
    final class Candidate {
        final Source source;
        final Manifest manifest;
        final Manifest.Entry entry;
        /** The commit of a remote repository's archive (lowercase), else null (always null for SourceProvider). */
        final String commit;
        final String identity;
        final String key;
        private Archive archive;
        /** True when read from a local package file (*.toml) that has no archive of files. */
        final boolean localPackageFile;
        /** True when returned by SourceProvider.readLocal with localStore=true (must be persisted to .lip/local). */
        final boolean localStore;
        /** Raw manifest bytes when localStore=true, for constructing the .lip/local archive. */
        final byte[] rawManifest;
        /** Whether it is a package of the state file, whose origin is read from its record ({@link #origin}). */
        boolean record;
        /** The source that the state file records for a package of it. */
        String recordedRef;
        /** Whether {@link #solve} was given it as an installed package. */
        boolean installed;
        private Origin origin;
        boolean originRead;

        Candidate(Source source, Manifest manifest, Manifest.Entry entry, String commit, Archive archive) {
            this(source, manifest, entry, commit, archive, false, false, null);
        }

        Candidate(Source source, Manifest manifest, Manifest.Entry entry, String commit, Archive archive,
                  boolean localPackageFile, boolean localStore, byte[] rawManifest) {
            this.source = source;
            this.manifest = manifest;
            this.entry = entry;
            this.commit = commit;
            this.identity = source.identity(manifest.id);
            this.key = key(identity);
            this.archive = archive;
            this.localPackageFile = localPackageFile;
            this.localStore = localStore;
            this.rawManifest = rawManifest;
        }

        /** The archive of the package (for a package of the state file: as its source names it now). */
        Archive archive() throws PackageException {
            if (archive == null) {
                Read r = read(source, commit, isProvidedSource(source) ? version() : null, false);
                if (r.archive == null && r.manifest != null && source.kind == Source.Kind.REPO && !isProvidedSource(source)) {
                    r.archive = git.archive(source.location, commit, source.toString());
                    hold(r.archive);
                }
                if (r.archive == null) throw r.failure.withArgument(source.toString());
                archive = r.archive;
            }
            return archive;
        }

        String version() {
            return manifest.version;
        }

        /** The origin when it is known without reading an archive; null otherwise. */
        Origin knownOrigin() {
            if (origin != null) return origin;
            if (!record) return origin = manifest.packageFile.equals(ToothCompat.FILE) ? Origin.TOOTH_JSON : Origin.PACKAGE_FILE;
            JsonElement marker = manifest.json.get(READ_FROM);
            if (marker != null) {
                boolean tooth = marker.isJsonPrimitive() && ToothCompat.FILE.equals(marker.getAsString());
                return origin = tooth ? Origin.TOOTH_JSON : Origin.PACKAGE_FILE;
            }
            if (isContentId(manifest.id) || !shapedDerived(manifest) || isProvidedSource(source)) return origin = Origin.PACKAGE_FILE;
            return null;
        }

        /** The origin, reading the archive of an installed package when needed: only for a decision that depends on it. */
        Origin origin() {
            if (knownOrigin() != null) return origin;
            origin = Origin.UNREADABLE;
            try {
                if (source.kind != Source.Kind.REPO || commit != null) {
                    Read r = read(source.withVariant(""), commit, null, false);
                    if (r.manifest != null && key(r.manifest.id).equals(key(manifest.id))) {
                        origin = r.manifest.packageFile.equals(ToothCompat.FILE) ? Origin.TOOTH_JSON : Origin.PACKAGE_FILE;
                        originRead = true;
                    }
                }
            } catch (PackageException e) {
                origin = Origin.UNREADABLE;
            }
            if (origin == Origin.UNREADABLE) {
                http.listener.warning("Cannot tell whether the installed package " + identity + " " + version() + " was read"
                        + " from a tooth.json, as its archive cannot be read; " + HostInternals.appName() + " takes it as written.");
            }
            return origin;
        }

        /** Whether {@code c} has the origin {@code o} and {@code d} the origin {@code p}; reads no archive needlessly. */
        static boolean origins(Candidate c, Origin o, Candidate d, Origin p) {
            Origin a = c.knownOrigin(), b = d.knownOrigin();
            if (a != null && a != o || b != null && b != p) return false;
            return c.origin() == o && d.origin() == p;
        }

        boolean uninstalling() {
            return uninstalling;
        }

        boolean roleVariantsOn() {
            return roleVariants;
        }

        boolean fromTooth() {
            return roleVariants && origin() == Origin.TOOTH_JSON;
        }

        /**
         * Whether it has the identity, version and commit of {@code p} (workspace 5); a local package also its path, as
         * another archive of the same version (a content package imported again) is other content.
         */
        boolean sameAs(StateFile.Pkg p) {
            if (record && recordedRef.equals(p.ref) && key.equals(key(p.identity()))) return true;
            return key(identity).equals(key(p.identity())) && version().equals(p.manifest.version)
                    && (commit == null ? p.commit == null : commit.equals(p.commit))
                    && (source.kind != Source.Kind.LOCAL || source.toString().equals(p.ref));
        }
    }

    private boolean shapedDerived(Manifest m) {
        for (String k : m.json.keySet()) {
            if (!k.equals("format") && !k.equals("id") && !k.equals("version") && !k.equals("info") && !k.equals("variants")) return false;
        }
        JsonElement variants = m.json.get("variants");
        if (variants == null || !variants.isJsonObject()) return false;
        for (Map.Entry<String, JsonElement> v : variants.getAsJsonObject().entrySet()) {
            if (!v.getValue().isJsonArray() || v.getValue().getAsJsonArray().size() != 1) return false;
            Manifest.Entry e = m.entry(v.getKey(), side, platform);
            if (e == null || e.hasAssetType("mcmod")) return false;
        }
        return true;
    }

    String readFrom(StateFile.Pkg p) {
        Candidate c = records.get(recordKey(p));
        if (c == null || !c.originRead) return null;
        return c.origin == Origin.TOOTH_JSON ? ToothCompat.FILE : Manifest.FILE;
    }

    private static String recordKey(StateFile.Pkg p) {
        return key(p.identity()) + "\n" + p.commit + "\n" + p.manifest.version + "\n" + p.ref;
    }

    /** The candidate that a package of the state file is (workspace 5, reinstalling); the same one per operation. */
    Candidate installed(StateFile.Pkg p) throws PackageException {
        Candidate known = records.get(recordKey(p));
        if (known != null) return known;
        Manifest.Entry e = p.manifest.entry(p.variant, side, platform);
        if (e == null) {
            throw new PackageException(PackageException.Kind.INVALID_WORKSPACE, p.identity(),
                    "The package file that the state file (" + StateFile.PATH + ") records for " + p.identity() + " "
                            + p.manifest.version + " has no entry of " + (p.variant.isEmpty() ? "the default variant"
                            : "the variant \"" + p.variant + "\"") + " for the side " + side + " and the platform " + platform
                            + ". If you passed --platform, pass the platform the workspace was installed for instead.");
        }
        Candidate c = new Candidate(Source.parse(p.ref), p.manifest, e, p.commit, null);
        c.record = true;
        c.recordedRef = p.ref;
        records.put(recordKey(p), c);
        return c;
    }

    /**
     * The archive of an asset: the package's own for "self"; for an embedded asset, the file {@code src} of the
     * package's own archive read as a ZIP archive; else the first of its urls that can be obtained.
     */
    Archive asset(Candidate c, Manifest.Asset a) throws PackageException {
        if (a.type.equals("self")) {
            if (c.localPackageFile) {
                throw new PackageException(PackageException.Kind.INVALID_PACKAGE, c.source.toString(),
                        "Cannot install " + c.identity + ": a local package file has no files for a \"self\" asset; "
                                + "install the package from a ZIP archive or a directory instead.");
            }
            return c.archive();
        }
        if (a.embedded()) {
            if (c.localPackageFile) {
                throw new PackageException(PackageException.Kind.INVALID_PACKAGE, c.source.toString(),
                        "Cannot install " + c.identity + ": a local package file has no embedded asset '" + a.src
                                + "'; install the package from a ZIP archive or a directory instead.");
            }
            Archive own = c.archive();
            String k = nestedKey(own, a.src);
            Archive cached = assets.get(k);
            if (cached != null) return cached;
            if (!own.isFile(a.src)) {
                throw new PackageException(PackageException.Kind.INVALID_PACKAGE, c.source.toString(), "Cannot install "
                        + c.identity + ": its asset (" + a.describe() + ") is missing, as the archive of the package has no"
                        + " file '" + a.src + "'. Report this to the author of the package.");
            }
            Archive z;
            try {
                z = Archive.nested(own, a.src, "The file '" + a.src + "' of the archive of " + c.identity, http.cacheDir());
            } catch (PackageException e) {
                throw new PackageException(e.kind, c.source.toString(), "Cannot install " + c.identity + ": " + e.getMessage()
                        + ". Report this to the author of the package.", e);
            }
            hold(z);
            assets.put(k, z);
            return z;
        }
        PackageException failure = null;
        for (String url : a.urls) {
            try {
                return download(url, c.identity);
            } catch (PackageException e) {
                if (!e.kind.equals(PackageException.Kind.NETWORK) && !e.kind.equals(PackageException.Kind.INVALID_PACKAGE)) throw e;
                failure = e;
            }
        }
        throw new PackageException(PackageException.Kind.NETWORK, c.source.toString(),
                "No url of a " + a.type + " asset of " + c.identity + " can be obtained: " + failure.getMessage(), failure);
    }

    private static String nestedKey(Archive own, String src) {
        return "src " + System.identityHashCode(own) + " " + src;
    }

    private Archive download(String url, String pkg) throws PackageException {
        Archive cached = assets.get(url);
        if (cached != null) return cached;
        PackageException failed = assetFailures.get(url);
        if (failed != null) throw failed;
        Archive z = http.zip(url, false, pkg);
        hold(z);
        assets.put(url, z);
        return z;
    }

    /**
     * Obtains the assets of the packages to install, several at once, and the files of git archives in one request
     * per repository. Failures are left for {@link #asset} to report in installation order.
     */
    void prefetchAssets(List<Member> added) throws PackageException {
        List<Parallel.Task> tasks = new ArrayList<>();
        Set<String> seen = new HashSet<>();
        Map<Git.GitArchive, Set<String>> blobs = new java.util.IdentityHashMap<>();
        List<Object[]> nested = new ArrayList<>();
        for (Member m : added) {
            Candidate c = m.candidate;
            for (Manifest.Asset a : c.entry.assets) {
                if (a.type.equals("self") || a.embedded()) {
                    if (c.localPackageFile) continue;
                    Archive own;
                    try {
                        own = c.archive();
                    } catch (PackageException e) {
                        if (interrupted(e)) throw e;
                        continue;
                    }
                    if (own instanceof Git.GitArchive) {
                        Set<String> files = blobs.get(own);
                        if (files == null) blobs.put((Git.GitArchive) own, files = new LinkedHashSet<>());
                        if (a.embedded()) files.add(a.src);
                        else files.addAll(Workspace.placed(own, c, a));
                    }
                    if (a.embedded() && own.concurrentReads() && own.isFile(a.src) && seen.add(nestedKey(own, a.src))) {
                        nested.add(new Object[] {own, a.src, c.identity});
                    }
                    continue;
                }
                if (a.urls.isEmpty() || !seen.add(String.join(" ", a.urls))) continue;
                boolean have = false;
                for (String url : a.urls) {
                    if (assets.containsKey(url)) { have = true; break; }
                    if (!assetFailures.containsKey(url)) break;
                }
                if (have) continue;
                tasks.add(() -> {
                    for (String url : a.urls) {
                        try {
                            download(url, c.identity);
                            return;
                        } catch (PackageException e) {
                            if (interrupted(e)) throw e;
                            assetFailures.put(url, e);
                            if (e.kind != PackageException.Kind.NETWORK && e.kind != PackageException.Kind.INVALID_PACKAGE) return;
                        }
                    }
                });
            }
        }
        if (!blobs.isEmpty()) {
            tasks.add(0, () -> {
                try {
                    git.prefetch(blobs);
                } catch (PackageException e) {
                    if (interrupted(e)) throw e;
                }
            });
        }
        if (tasks.size() > 1 || !blobs.isEmpty() || memo.preparing) settle(Parallel.all(tasks, http.cancel));
        tasks.clear();
        for (Object[] n : nested) {
            Archive own = (Archive) n[0];
            String src = (String) n[1], k = nestedKey(own, src);
            if (assets.containsKey(k)) continue;
            tasks.add(() -> {
                try {
                    Archive z = Archive.nested(own, src, "The file '" + src + "' of the archive of " + n[2], http.cacheDir());
                    hold(z);
                    assets.put(k, z);
                } catch (PackageException e) {
                    if (interrupted(e)) throw e;
                }
            });
        }
        if (tasks.size() > 1) settle(Parallel.all(tasks, http.cancel));
    }

    private static boolean interrupted(PackageException e) {
        return e.kind == PackageException.Kind.CANCELLED || e.kind == PackageException.Kind.TIMEOUT;
    }

    /** Ends a prefetch: only cancellation ends the operation here. */
    private void settle(Exception[] failures) throws PackageException {
        PackageException.checkCancel(http.cancel);
        for (Exception e : failures) {
            if (e instanceof PackageException && interrupted((PackageException) e)) throw (PackageException) e;
        }
    }

    static final class Read {
        volatile Archive archive;
        Manifest manifest;
        boolean localPackageFile;
        boolean localStore;
        boolean local, refreshed;
        byte[] rawManifest;
        PackageException failure;
        /** The warning of a failure met while prefetching, reported when the read is used. */
        String warning;
    }

    private String scope() {
        return side + " " + platform + " " + gameVersion;
    }

    private String readKey(Source s, String commit, String tagVersion, boolean provided) {
        if (s.kind != Source.Kind.REPO) return s.kind + " " + s.location;
        if (provided) return "provided " + key(s.location) + "#" + s.variant + "@" + tagVersion + " " + scope();
        return s.kind + " " + key(s.location) + "@" + commit + "@" + tagVersion;
    }

    /** Obtains an archive and reads its package file (memoised); failures that mean "no candidate" are kept in it. */
    private Read read(Source s, String commit, String tagVersion, boolean fresh) throws PackageException {
        return read(s, commit, tagVersion, fresh, false);
    }

    private Read read(Source s, String commit, String tagVersion, boolean fresh, boolean ahead) throws PackageException {
        boolean provided = isProvidedSource(s);
        String k = readKey(s, commit, tagVersion, provided);
        Read r = reads.get(k);
        if (r != null && fresh && !r.refreshed) r = null;
        if (r != null) {
            if (!ahead && r.warning != null) {
                http.listener.warning(r.warning);
                r.warning = null;
            }
            return r;
        }
        r = new Read();
        r.refreshed = fresh;
        r.local = s.kind == Source.Kind.LOCAL;
        try {
            if (provided) {
                ProvidedPackage pp;
                try {
                    pp = sourceProvider.readPackage(queryFor(s), tagVersion, cancel);
                } catch (LipException e) {
                    throw PackageException.fromHost("Cannot read " + s.location + "@" + tagVersion, e);
                }
                if (pp == null || pp.manifest() == null) {
                    throw notPackage(s, s.location + " has no version " + tagVersion);
                }
                Archive a = Archive.fromReader(pp.archive(), cancel);
                hold(a);
                r.archive = a;
                Manifest m = Manifest.parseToml(pp.manifest());
                if (!key(m.id).equals(key(s.location))) {
                    throw notPackage(s, "its id " + m.id + " is not " + s.location);
                }
                if (tagVersion != null && !m.version.equals(tagVersion)) {
                    throw notPackage(s, "its version " + m.version + " is not " + tagVersion);
                }
                r.manifest = m;
            } else if (s.kind == Source.Kind.REPO) {
                Archive a = git.archive(s.location, commit, s.toString());
                hold(a);
                r.archive = a;
                Manifest m = gitManifest(a, s, commit, tagVersion);
                if (!key(m.id).equals(key(s.location))) {
                    throw notPackage(s, "its id " + m.id + " is not " + s.location);
                }
                if (tagVersion != null && m.packageFile.equals(Manifest.FILE) && !m.version.equals(tagVersion)) {
                    throw notPackage(s, "its version " + m.version + " is not the tag version " + tagVersion);
                }
                r.manifest = m;
            } else if (s.kind == Source.Kind.URL) {
                Archive a = http.zip(s.location, fresh, s.toString());
                hold(a);
                r.archive = a;
                Manifest m = Manifest.read(a.read(Manifest.FILE), a.read(ToothCompat.FILE), side, platform, null);
                r.manifest = m;
            } else {
                readLocalInto(s, r);
            }
        } catch (IOException e) {
            r.failure = notPackage(s, String.valueOf(e.getMessage()));
        } catch (PackageException e) {
            if (e.kind != PackageException.Kind.NETWORK && e.kind != PackageException.Kind.INVALID_PACKAGE) throw e;
            r.failure = e;
        }
        if (r.failure != null) {
            String warning = s + (commit == null ? "" : " at " + commit) + ": " + r.failure.getMessage();
            if (ahead || memo.preparing) r.warning = warning;
            else http.listener.warning(warning);
        }
        reads.put(k, r);
        return r;
    }

    /** The package file of a commit, parsed once for the process. */
    private Manifest gitManifest(Archive a, Source s, String commit, String tagVersion) throws IOException, PackageException {
        String k = "manifest " + key(s.location) + " " + commit
                + (a.isFile(Manifest.FILE) ? "" : " " + side + " " + platform + " " + tagVersion);
        Manifest m = ObjectStore.get(k);
        if (m != null) return m;
        a.prefetch(Arrays.asList(Manifest.FILE, ToothCompat.FILE));
        byte[] toml = a.read(Manifest.FILE), tooth = toml == null ? a.read(ToothCompat.FILE) : null;
        m = Manifest.read(toml, tooth, side, platform, tagVersion);
        byte[] raw = toml != null ? toml : tooth;
        // A template may read the date: such a package file is parsed each time.
        if (!new String(raw, java.nio.charset.StandardCharsets.UTF_8).contains("{{")) ObjectStore.put(k, m, 1024 + 8L * raw.length);
        return m;
    }

    private void readLocalInto(Source s, Read r) throws IOException, PackageException {
        File local = new File(s.location);
        if (!local.exists()) {
            throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, s.toString(), s.location + " does not exist");
        }
        String lower = local.getName().toLowerCase(Locale.ROOT);
        if (local.isFile() && lower.endsWith(".toml")) {
            byte[] toml = Files.readAllBytes(local.toPath());
            Manifest m = Manifest.parseToml(toml);
            Archive a = Archive.inMemory(Collections.singletonMap(Manifest.FILE, toml));
            hold(a);
            r.archive = a;
            r.manifest = m;
            r.localPackageFile = true;
            return;
        }
        if (local.isFile() && lower.endsWith(".mcmodpack")) {
            Archive a = Archive.snapshot(local, http.cacheDir());
            hold(a);
            r.archive = a;
            Manifest m = Manifest.read(a.read(Manifest.FILE), a.read(ToothCompat.FILE), side, platform, null);
            Manifest.Entry entry = m.entry(s.variant, side, platform);
            if (entry != null && (!entry.modpack || !hasGameDependency(entry))) {
                throw new PackageException(PackageException.Kind.NOT_A_MODPACK, s.toString(),
                        s.location + " is not a modpack with a game dependency");
            }
            r.manifest = m;
            return;
        }
        // Try native LeviMC package (ZIP or directory with lip.toml or tooth.json at root).
        Archive nativeArchive = null;
        try {
            nativeArchive = Archive.snapshot(local, http.cacheDir());
        } catch (PackageException notZip) {
            if (notZip.kind != PackageException.Kind.INVALID_PACKAGE) throw notZip;
        }
        if (nativeArchive != null) {
            if (nativeArchive.isFile(Manifest.FILE) || nativeArchive.isFile(ToothCompat.FILE)) {
                hold(nativeArchive);
                r.archive = nativeArchive;
                r.manifest = Manifest.read(nativeArchive.read(Manifest.FILE), nativeArchive.read(ToothCompat.FILE),
                        side, platform, null);
                return;
            }
            nativeArchive.close();
        }
        // Delegate unrecognized local file/directory to Host.sourceProvider.readLocal.
        if (sourceProvider != null) {
            ProvidedPackage pp;
            try {
                pp = sourceProvider.readLocal(local.getAbsoluteFile(), side, platform, cancel);
            } catch (LipException e) {
                throw PackageException.fromHost("Cannot read local package " + s.location, e);
            }
            if (pp != null && pp.manifest() != null) {
                Manifest m = Manifest.parseToml(pp.manifest());
                Archive a = Archive.fromReader(pp.archive(), cancel);
                hold(a);
                r.archive = a;
                r.manifest = m;
                r.localStore = pp.localStore();
                r.rawManifest = pp.manifest();
                return;
            }
        }
        throw new PackageException(PackageException.Kind.LOCAL_NOT_A_PACKAGE, s.toString(),
                s.location + " is not a package");
    }

    static boolean hasGameDependency(Manifest.Entry entry) {
        if (entry == null) return false;
        for (String k : entry.deps.keySet()) {
            if (SourceChecks.isGameDependencyKey(k)) return true;
        }
        return false;
    }

    /** Keeps a Closeable (archive or host ArchiveReader) open until the resolver closes. */
    void hold(Closeable c) {
        memo.hold(c);
    }

    int heldArchives() {
        int n = 0;
        for (Read r : reads.values()) if (r.archive != null) n++;
        return n;
    }

    private static PackageException notPackage(Source s, String why) {
        return new PackageException(PackageException.Kind.INVALID_PACKAGE, s.toString(), s + " is not a package: " + why);
    }

    /** The branches and tags of a remote repository (memoised for the operation), or the failure. */
    private List<Git.Ref> refs(String repo) throws PackageException {
        Object v = refs.get(key(repo));
        if (v == null) {
            Http.progress(http.listener, "resolve:" + repo, ProgressStage.RESOLVE, repo, ProgressUnit.PACKAGES, 0, 0, false);
            try {
                try {
                    v = git.lsRefs(repo);
                } catch (PackageException e) {
                    if (e.kind != PackageException.Kind.NETWORK) throw e;
                    v = e;
                }
                refs.put(key(repo), v);
            } finally {
                Http.progress(http.listener, "resolve:" + repo, ProgressStage.RESOLVE, repo, ProgressUnit.PACKAGES, 1, 1, true);
            }
        }
        if (v instanceof PackageException) throw (PackageException) v;
        @SuppressWarnings("unchecked") List<Git.Ref> list = (List<Git.Ref>) v;
        return list;
    }

    /** The SemVer versions of a SourceProvider-handled location (memoised for the operation). */
    private List<SemVerCore> providedVersions(Source s) throws PackageException {
        String k = key(s.location) + "#" + s.variant + " " + scope();
        Object v = providedVersionLists.get(k);
        if (v == null) {
            try {
                try {
                    Http.progress(http.listener, "resolve:" + s.location, ProgressStage.RESOLVE, s.location, ProgressUnit.PACKAGES, 0, 0, false);
                    List<ProvidedVersion> raw = sourceProvider.listVersions(queryFor(s), cancel);
                    List<SemVerCore> parsed = new ArrayList<>();
                    if (raw != null) {
                        for (ProvidedVersion pv : raw) {
                            if (pv == null) continue;
                            SemVerCore sv = SemVerCore.parse(pv.version());
                            if (sv != null) parsed.add(sv);
                        }
                    }
                    parsed.sort(Comparator.reverseOrder());
                    v = parsed;
                } catch (LipException e) {
                    PackageException pe = PackageException.fromHost("Cannot list versions of " + s.location, e);
                    if (pe.kind != PackageException.Kind.NETWORK && pe.kind != PackageException.Kind.INVALID_PACKAGE) throw pe;
                    v = pe;
                }
                providedVersionLists.put(k, v);
            } finally {
                Http.progress(http.listener, "resolve:" + s.location, ProgressStage.RESOLVE, s.location, ProgressUnit.PACKAGES, 1, 1, true);
            }
        }
        if (v instanceof PackageException) throw (PackageException) v;
        @SuppressWarnings("unchecked") List<SemVerCore> list = (List<SemVerCore>) v;
        return list;
    }

    Candidates resolve(Source s, String range, boolean fresh) throws PackageException {
        return resolve(s, range, fresh, false);
    }

    Candidates resolve(Source s, String range, boolean fresh, boolean toothDependent) throws PackageException {
        String k = s + "\n" + range + "\n" + fresh + (toothDependent ? "\nrole" : "");
        Candidates c = resolved.get(k);
        if (c == null) {
            resolved.put(k, c = new Candidates(s, range, fresh));
            c.toothDependent = toothDependent;
        }
        return c;
    }

    private static void selectRefs(Source source, SemVerCore.Range range, List<Git.Ref> refs, List<String[]> archives) {
        String want = source.version != null ? "refs/tags/v" + source.version : source.branch != null
                ? "refs/heads/" + source.branch : source.tag != null ? "refs/tags/" + source.tag : null;
        List<Object[]> tags = new ArrayList<>();
        for (Git.Ref r : refs) {
            String tag = r.name.startsWith("refs/tags/v") ? r.name.substring(11) : null;
            SemVerCore v = SemVerCore.parse(tag);
            if (want != null && r.name.equals(want)) {
                archives.add(new String[] {r.commit, source.branch == null && v != null ? tag : null});
            } else if (want == null && v != null && (range == null || range.matches(v))) {
                tags.add(new Object[] {v, r.name, r.commit});
            }
        }
        tags.sort(Comparator.comparing((Object[] t) -> (SemVerCore) t[0]).thenComparing(t -> (String) t[1]).reversed());
        for (Object[] t : tags) archives.add(new String[] {(String) t[2], ((String) t[1]).substring(11)});
    }

    /**
     * The installed package that the commit {@code commit} of the repository of {@code s} is, whose recorded package
     * file stands for that of the commit; null when there is none or its origin would have to be read.
     */
    private Candidate unchanged(Source s, String commit, String tagVersion) {
        if (commit == null || s.kind != Source.Kind.REPO || present.isEmpty()) return null;
        Candidate c = present.get(key(s.identity(s.location)));
        if (c == null || !c.record || !commit.equals(c.commit) || c.source.kind != Source.Kind.REPO
                || !key(c.source.location).equals(key(s.location)) || !c.source.variant.equals(s.variant)) return null;
        if (tagVersion == null || !tagVersion.equals(c.version())) return null;
        if (roleVariants && c.knownOrigin() == null) return null;
        if (roleVariants && c.knownOrigin() == Origin.TOOTH_JSON) return null;
        return c;
    }

    /** The candidates of one source and range, read as far as they are asked for. */
    final class Candidates {
        final Source source;
        final String rangeText;
        private final SemVerCore.Range range;
        private final boolean fresh;
        /** {commit, tag version} of each archive in order; {null, null} for a URL or a local path. */
        private final List<String[]> archives = new ArrayList<>();
        private final List<Candidate> loaded = new ArrayList<>();
        private int next;
        private boolean entryless;
        private boolean entrylessFile, entrylessTooth;
        private PackageException failure;
        boolean toothDependent;

        Candidates(Source s, String rangeText, boolean fresh) throws PackageException {
            this.source = s;
            this.rangeText = rangeText;
            this.range = rangeText == null ? null : SemVerCore.Range.parse(rangeText);
            this.fresh = fresh;
            if (rangeText != null && range == null) {
                throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, rangeText, "'" + rangeText + "' is not a range");
            }
            if (s.kind != Source.Kind.REPO) {
                archives.add(new String[2]);
            } else if (isProvidedSource(s)) {
                if (s.branch != null || s.tag != null || s.rev != null) {
                    throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, s.toString(),
                            "A package from " + s.location + " can be selected by version only, not by branch, tag or commit.");
                }
                try {
                    for (SemVerCore v : providedVersions(s)) {
                        if (s.version != null && v.compareTo(s.version) != 0) continue;
                        if (range == null || range.matches(v)) archives.add(new String[] {null, v.toString()});
                    }
                } catch (PackageException e) {
                    failure = e;
                }
            } else if (s.rev != null) {
                archives.add(new String[] {s.rev, null});
            } else {
                try {
                    selectRefs(s, range, refs(s.location), archives);
                } catch (PackageException e) {
                    failure = e;
                }
            }
        }

        Candidate get(int i) throws PackageException {
            while (loaded.size() <= i && next < archives.size()) {
                String[] a = archives.get(next++);
                Http.progress(http.listener, "resolve:" + source, ProgressStage.RESOLVE, source.toString(), ProgressUnit.PACKAGES,
                        next - 1, archives.size(), false);
                Candidate same = unchanged(source, a[0], a[1]);
                if (same != null) {
                    if (range == null || range.matches(same.version())) {
                        loaded.add(new Candidate(source, same.manifest, same.entry, a[0], null));
                    }
                    continue;
                }
                Read r = read(source, a[0], a[1], fresh);
                Source as = toothDependent && r.manifest != null && !r.manifest.packageFile.equals(ToothCompat.FILE)
                        ? source.withVariant(roleCanonical(source.variant)) : source;
                Manifest.Entry e = r.manifest == null ? null : r.manifest.entry(as.variant, side, platform);
                if (r.manifest == null) failure = r.failure;
                else if (e == null) {
                    entryless = true;
                    if (r.manifest.packageFile.equals(ToothCompat.FILE)) entrylessTooth = true;
                    else entrylessFile = true;
                } else if (range == null || range.matches(r.manifest.version)) {
                    loaded.add(new Candidate(as, r.manifest, e, a[0], r.archive, r.localPackageFile, r.localStore, r.rawManifest));
                    continue;
                }
                if (source.kind == Source.Kind.REPO && !isProvidedSource(source)) r.archive = null;
            }
            return i < loaded.size() ? loaded.get(i) : null;
        }

        PackageException none() {
            String what = source + (rangeText == null ? "" : " " + rangeText);
            if (entryless) {
                PackageException e = new PackageException(PackageException.Kind.NO_ENTRY_FOR_ENVIRONMENT, source.toString(),
                        "No package of " + what + " has an entry for the side " + side + " and the platform " + platform);
                if (!roleVariants || !isRoleVariant(source.variant) || toothDependent || failure != null) return e;
                if (entrylessFile && !entrylessTooth) {
                    String want = source.withVariant(roleCanonical(source.variant)).identity(source.location);
                    return new PackageException(e.kind, e.argument, e.getMessage() + ": its releases read from a lip.toml"
                            + " keep the build of the client in " + want + "; request " + want + " instead", null,
                            PackageException.RoleFailure.CLIENT_VARIANT_NOT_IN_PACKAGE_FILE);
                }
                if (entrylessTooth && !entrylessFile) {
                    return e.withRoleFailure(PackageException.RoleFailure.CLIENT_VARIANT_NOT_IN_TOOTH_JSON);
                }
                return e;
            }
            if (failure != null && failure.kind == PackageException.Kind.NETWORK) return failure.withArgument(source.toString());
            return new PackageException(PackageException.Kind.NO_PACKAGE_FOUND, source.toString(), "No package found for "
                    + what + (failure != null ? ": " + failure.getMessage() : archives.isEmpty() ? ": no matching tag" : ""));
        }
    }

    static final class Request {
        final Source source;
        final String range;
        final boolean explicit;
        final boolean fresh;
        final boolean keep;
        final String neededBy;
        boolean toothDependent;
        /** The package whose dependency on a role variant this is, while its origin is not asked for yet. */
        Candidate dependent;
        /** The installed package that satisfies this request locally (lip-workspace(7), "Installed packages"). */
        Candidate local;
        /** The source to record for {@link #local}; null keeps the recorded one. */
        String localRef;
        /** Whether only candidates that fit the chosen game satisfy this dependency. */
        boolean fitGame;
        private SemVerCore.Range parsed;

        boolean inRange(String version) {
            if (range == null) return true;
            if (parsed == null) parsed = SemVerCore.Range.parse(range);
            return parsed != null && parsed.matches(version);
        }

        Request(Source source, String range, boolean explicit, boolean fresh, boolean keep, String neededBy) {
            this.source = source;
            this.range = range;
            this.explicit = explicit;
            this.fresh = fresh;
            this.keep = keep;
            this.neededBy = neededBy;
        }
    }

    /** Whether two packages are two builds of one package (lip-workspace(7), "Role variants", rule 2). */
    boolean clash(Candidate a, Candidate b) {
        if (!roleVariants) return false;
        Candidate role = isRoleVariant(a.source.variant) ? a : b, plain = role == a ? b : a;
        if (!isRoleVariant(role.source.variant) || isRoleVariant(plain.source.variant)
                || !roleCanonical(role.source.variant).equals(plain.source.variant)) return false;
        return Candidate.origins(role, Origin.TOOTH_JSON, plain, Origin.PACKAGE_FILE);
    }

    static final class Member {
        final Candidate candidate;
        boolean explicit;
        /** The source to record for a kept package; null keeps the recorded one. */
        String ref;

        Member(Candidate candidate, boolean explicit) {
            this.candidate = candidate;
            this.explicit = explicit;
        }
    }

    static boolean satisfies(Candidate c, Request r) {
        Source a = c.source, b = r.source;
        if (a.kind != b.kind) return false;
        if (a.kind != Source.Kind.REPO) {
            if (!a.location.equals(b.location)) return false;
        } else if (!key(a.location).equals(key(b.location)) || b.hasRef() && !refKey(a).equals(refKey(b))) {
            return false;
        }
        if (!a.variant.equals(b.variant) && (!r.toothDependent || !a.variant.equals(roleCanonical(b.variant)))) return false;
        if (!r.inRange(c.version())) return false;
        return a.variant.equals(b.variant) || c.origin() == Origin.PACKAGE_FILE;
    }

    private static String refKey(Source s) {
        return s.version != null ? "v" + s.version : s.branch != null ? "b" + s.branch : s.tag != null ? "t" + s.tag : "r" + s.rev;
    }

    /** Why a game dependency {@code r} cannot be one on this side; null when it can. */
    private String buildProblem(Request r) {
        String variant = Virtual.checkVariant(r.source.location, r.source.variant);
        if (variant != null) return variant;
        if (Manifest.SIDE_CLIENT.equals(side) && !r.source.variant.isEmpty()) {
            return "the client has no build \"" + r.source.variant + "\" of the game; it is one of the server";
        }
        return null;
    }

    /** Why the game {@code game} of the build {@code hint} does not satisfy {@code r}; null when it does. */
    private static String gameProblem(Request r, String game, String hint) {
        if (!r.source.variant.isEmpty() && !hint.isEmpty() && !hint.equals(r.source.variant)) {
            return "the game of the workspace is the build " + hint + " of the server, not " + r.source.variant;
        }
        if (r.range != null && !Virtual.satisfies(game, r.range)) {
            return "the game of the workspace is Minecraft " + game + ", which " + r.range + " does not match";
        }
        if (r.source.version != null) {
            for (String v : Virtual.versionsOf(game)) if (SemVerCore.parse(v).compareTo(r.source.version) == 0) return null;
            return "the game of the workspace is Minecraft " + game + ", not " + r.source.version;
        }
        return null;
    }

    /** The game dependencies of {@code c}. */
    static List<Request> gameDependencies(Candidate c) throws PackageException {
        List<Request> out = new ArrayList<>();
        for (Map.Entry<String, String> d : c.entry.deps.entrySet()) {
            if (!SourceChecks.isGameDependencyKey(d.getKey())) continue;
            Source s = Source.parse(d.getKey());
            if (Virtual.is(s)) out.add(new Request(s, d.getValue(), false, false, true, c.identity));
        }
        return out;
    }

    /** What the game request or dependency {@code r} needs of the game of the workspace, as {@link #solve} records it. */
    GameNeed need(Request r) {
        return new GameNeed(r, game != null && gameProblem(r, game, gameHint) == null && !(r.fresh && r.neededBy == null));
    }

    boolean validGame(Request r) {
        return buildProblem(r) == null;
    }

    /** Whether {@link #chosenGame} satisfies the game dependencies of {@code c}. */
    boolean fitsChosenGame(Candidate c) throws PackageException {
        if (chosenGame == null) return true;
        for (Request d : gameDependencies(c)) {
            if (buildProblem(d) != null || gameProblem(d, chosenGame, chosenHint) != null) return false;
        }
        return true;
    }

    List<Member> solve(List<Request> requests, List<Candidate> installed) throws PackageException {
        gameNeeds.clear();
        requested.clear();
        passedOver = false;
        Search s = new Search();
        for (Candidate c : installed) {
            c.installed = true;
            s.installed.put(c.key, c);
        }
        List<Request> agenda = new ArrayList<>();
        for (Request r : requests) if (r.source.hasRef()) agenda.add(r);
        for (Request r : requests) if (!r.source.hasRef()) agenda.add(r);
        if (!uninstalling) {
            for (Request r : agenda) if (r.source.kind == Source.Kind.REPO) requested.add(key(r.source.identity(r.source.location)));
            prefetch(agenda, s.installed, s.members.keySet(), true);
        }
        if (!s.search(agenda, 0)) throw s.failure;
        return order(s.members);
    }

    /** The identities that the requests of the running {@link #solve} name. */
    private final Set<String> requested = new HashSet<>();

    private static final int MAX_EXPLORED = 256;

    /**
     * Reads ahead, several at once, what resolving {@code requests} is likely to need: their version lists and first
     * candidates and, with {@code deep}, those of their dependencies. Dependencies that an installed or selected
     * package satisfies are left out. Nothing is decided here: {@link #solve} finds the results in the memo.
     */
    void prefetch(List<Request> requests, Map<String, Candidate> installed, Set<String> selected, boolean deep)
            throws PackageException {
        List<Request> level = requests;
        boolean first = true;
        while (!level.isEmpty()) {
            List<Request> todo = new ArrayList<>();
            Set<String> sources = new HashSet<>();
            List<Request> next = Collections.synchronizedList(new ArrayList<Request>());
            for (Request r : level) {
                Source s = r.source;
                if (Virtual.is(s) || isContent(s) || s.kind == Source.Kind.LOCAL) continue;
                String id = s.kind == Source.Kind.REPO ? key(s.identity(s.location)) : null;
                if (r.local != null) {
                    if (deep) dependenciesOf(r.local.entry, r.local.identity, next);
                    continue;
                }
                if (r.neededBy != null && id != null && (selected.contains(id) || requested.contains(id))) continue;
                if (r.keep) {
                    Candidate kept = keptFor(r, id, installed);
                    if (kept != null) {
                        if (deep && r.neededBy == null) dependenciesOf(kept.entry, kept.identity, next);
                        continue;
                    }
                }
                if (!memo.concurrent && isProvidedSource(s)) continue;
                if (!sources.add(key(s.location))) continue;
                if (explored.size() >= MAX_EXPLORED || !explored.add(s + "\n" + r.range + "\n" + r.fresh)) continue;
                todo.add(r);
            }
            // One source alone gains nothing; the search reads it and then prefetches its dependencies.
            if (todo.size() < 2 && (first || !deep)) {
                if (todo.size() == 1) explored.remove(todo.get(0).source + "\n" + todo.get(0).range + "\n" + todo.get(0).fresh);
                if (!deep || next.isEmpty()) return;
                todo.clear();
            }
            List<Parallel.Task> tasks = new ArrayList<>();
            for (Request r : todo) {
                tasks.add(() -> {
                    try {
                        Manifest.Entry e = explore(r);
                        if (e != null && deep) dependenciesOf(e, r.source.toString(), next);
                    } catch (PackageException | RuntimeException e) {
                        if (e instanceof PackageException && interrupted((PackageException) e)) throw e;
                    }
                });
            }
            settle(Parallel.all(tasks, http.cancel));
            level = new ArrayList<>(next);
            first = false;
        }
    }

    private Candidate keptFor(Request r, String id, Map<String, Candidate> installed) throws PackageException {
        if (id == null) {
            for (Candidate c : installed.values()) if (satisfies(c, r)) return c;
            return null;
        }
        Candidate c = installed.get(id);
        if (c == null && roleVariants && isRoleVariant(r.source.variant)) {
            c = installed.get(key(r.source.withVariant(roleCanonical(r.source.variant)).identity(r.source.location)));
            return c != null && r.inRange(c.version()) ? c : null;
        }
        if (c == null || !satisfies(c, r)) return null;
        return r.neededBy != null && !fitsChosenGame(c) ? null : c;
    }

    private void dependenciesOf(Manifest.Entry e, String by, List<Request> out) {
        if (noDependencies) return;
        for (Map.Entry<String, String> d : e.deps.entrySet()) {
            try {
                out.add(new Request(Source.parse(d.getKey()), d.getValue(), false, false, true, by));
            } catch (PackageException ignored) {
            }
        }
    }

    /** Reads ahead the first candidates of remote requests whose content does not depend on the game. */
    void explore(List<Request> requests) throws PackageException {
        List<Parallel.Task> tasks = new ArrayList<>();
        Set<String> seen = new HashSet<>();
        for (Request r : requests) {
            Source s = r.source;
            if (Virtual.is(s) || isContent(s) || s.kind == Source.Kind.LOCAL || isProvidedSource(s)) continue;
            if (seen.add(key(s.location))) tasks.add(() -> exploreOne(r));
        }
        settle(Parallel.all(tasks, http.cancel));
    }

    void exploreOne(Request r) throws PackageException {
        explore(r);
    }

    /** Reads the first candidate of {@code r} into the memo; returns its entry, or null. */
    private Manifest.Entry explore(Request r) throws PackageException {
        Source s = r.source;
        SemVerCore.Range range = r.range == null ? null : SemVerCore.Range.parse(r.range);
        if (r.range != null && range == null) return null;
        List<String[]> archives = new ArrayList<>();
        if (s.kind != Source.Kind.REPO) {
            archives.add(new String[2]);
        } else if (isProvidedSource(s)) {
            if (s.branch != null || s.tag != null || s.rev != null) return null;
            for (SemVerCore v : providedVersions(s)) {
                if (s.version != null && v.compareTo(s.version) != 0) continue;
                if (range == null || range.matches(v)) archives.add(new String[] {null, v.toString()});
            }
        } else if (s.rev != null) {
            archives.add(new String[] {s.rev, null});
        } else {
            selectRefs(s, range, refs(s.location), archives);
        }
        for (int i = 0; i < Math.min(archives.size(), 3); i++) {
            String[] a = archives.get(i);
            Candidate same = unchanged(s, a[0], a[1]);
            if (same != null) return same.entry;
            Read got = read(s, a[0], a[1], r.fresh, true);
            if (got.manifest == null) {
                if (got.failure != null && got.failure.kind == PackageException.Kind.NETWORK) return null;
                continue;
            }
            Manifest.Entry e = got.manifest.entry(s.variant, side, platform);
            if (e != null && (range == null || range.matches(got.manifest.version))) return e;
        }
        return null;
    }

    static final class GameNeed {
        final Request request;
        final boolean satisfied;

        GameNeed(Request request, boolean satisfied) {
            this.request = request;
            this.satisfied = satisfied;
        }
    }

    final List<GameNeed> gameNeeds = new ArrayList<>();

    private final class Search {
        final List<GameNeed> needs = gameNeeds;
        final Map<String, Member> members = new LinkedHashMap<>();
        final Map<String, Candidate> installed = new HashMap<>();
        PackageException failure;

        boolean search(List<Request> agenda, int i) throws PackageException {
            if (i == agenda.size()) return true;
            Request r = agenda.get(i);
            if (Virtual.is(r.source)) {
                if (uninstalling) return search(agenda, i + 1);
                String build = build(r);
                if (build != null) {
                    if (r.neededBy == null) {
                        throw new PackageException(PackageException.Kind.GAME_VERSION_UNSUPPORTED, r.source.toString(), build);
                    }
                    return fail(r, null, build);
                }
                String why = game(r);
                if (why != null && !gameInstallable) {
                    if (r.neededBy == null) {
                        throw new PackageException(PackageException.Kind.GAME_VERSION_UNSUPPORTED, r.source.toString(), why);
                    }
                    return fail(r, null, why);
                }
                needs.add(new GameNeed(r, why == null && !(r.fresh && r.neededBy == null)));
                if (search(agenda, i + 1)) return true;
                needs.remove(needs.size() - 1);
                return false;
            }
            if (r.local != null && !members.containsKey(r.local.key)) {
                return select(agenda, i, r, r.local);
            }
            if (isContent(r.source)) {
                return content(agenda, i, r);
            }
            if (r.source.kind != Source.Kind.REPO) {
                for (Member m : members.values()) {
                    if (standsIn(m.candidate, r)) return reuse(agenda, i, r, m);
                }
                Candidate keep = null;
                if (r.keep) for (Candidate c : installed.values()) if (standsIn(c, r)) keep = c;
                return choose(agenda, i, r, keep);
            }
            String staticIdentity = key(r.source.identity(r.source.location));
            String canonical = key(r.source.withVariant(roleCanonical(r.source.variant)).identity(r.source.location));
            boolean role = r.dependent != null || r.toothDependent;
            Member exact = members.get(staticIdentity);
            if (exact != null && standsIn(exact.candidate, r)) return reuse(agenda, i, r, exact);
            if (role) {
                Member other = members.get(canonical);
                if (other != null && r.inRange(other.candidate.version()) && (other.candidate.source.kind == Source.Kind.REPO
                        || uninstalling && other.candidate.installed)) {
                    if (sole(r, staticIdentity, other.candidate)) {
                        return reuse(agenda, i, r, other);
                    }
                    decide(r, other.candidate);
                    if (standsIn(other.candidate, r)) return reuse(agenda, i, r, other);
                }
            }
            if (exact != null) {
                return fail(r, null, "it needs another package of the identity " + exact.candidate.identity);
            }
            Candidate keep = null;
            if (r.keep) {
                Candidate c = installed.get(staticIdentity);
                Candidate o = role ? installed.get(canonical) : null;
                if (c != null && !standsIn(c, r)) c = null;
                if (o != null && (!r.inRange(o.version()) || o.source.kind != Source.Kind.REPO
                        && !(uninstalling && o.installed))) o = null;
                if (c != null) {
                    keep = c;
                    if (o != null) decide(r, o);
                } else if (o != null) {
                    if (sole(r, staticIdentity, o)) {
                        keep = o;
                    } else {
                        decide(r, o);
                        if (standsIn(o, r)) keep = o;
                    }
                }
            }
            return choose(agenda, i, r, keep);
        }

        /** Whether, in an uninstall, only the canonical installed package can satisfy {@code r} without reading an origin. */
        private boolean sole(Request r, String exact, Candidate o) {
            if (!uninstalling || !o.installed) return false;
            Candidate c = installed.get(exact);
            if (c != null && r.inRange(c.version())) return false;
            Origin b = o.knownOrigin();
            if (r.dependent != null) return b == null || b == Origin.PACKAGE_FILE;
            return r.toothDependent && b == null;
        }

        /** Settles whether {@code r} names role variants; {@code other}, when given, is the package that would satisfy it so. */
        private void decide(Request r, Candidate other) {
            if (r.dependent == null) return;
            if (other != null) {
                if (other.knownOrigin() != null && other.knownOrigin() != Origin.PACKAGE_FILE) return;
            }
            r.toothDependent = r.dependent.fromTooth();
            r.dependent = null;
        }

        private boolean reuse(List<Request> agenda, int i, Request r, Member m) throws PackageException {
            boolean was = m.explicit;
            m.explicit |= r.explicit;
            if (search(agenda, i + 1)) return true;
            m.explicit = was;
            return false;
        }

        private boolean choose(List<Request> agenda, int i, Request r, Candidate keep) throws PackageException {
            Candidates cs = null;
            int tried = 0;
            if (keep != null && r.neededBy != null && !fitsChosenGame(keep)) {
                keep = null;
                r.fitGame = true;
                passedOver = true;
            }
            for (int k = keep == null ? 0 : -1; ; k++) {
                if (k >= 0 && cs == null) {
                    decide(r, null);
                    cs = resolve(r.source, r.range, r.fresh, r.toothDependent);
                }
                Candidate c = k < 0 ? keep : cs.get(k);
                if (c == null) break;
                if (k >= 0 && keep != null && c.version().equals(keep.version()) && c.key.equals(keep.key)) continue;
                tried++;
                String id = c.key;
                if (r.fitGame && !fitsChosenGame(c)) {
                    fail(r, null, c.identity + " " + c.version() + " does not fit the game " + chosenGame);
                    continue;
                }
                if (members.containsKey(id)) {
                    fail(r, null, "its package " + c.identity + " is already selected from " + members.get(id).candidate.source);
                    if (r.source.kind == Source.Kind.REPO && !r.toothDependent) break;
                    continue;
                }
                if (select(agenda, i, r, c)) return true;
            }
            if (tried == 0) {
                PackageException none = cs.none();
                if (r.neededBy == null) throw none;
                return fail(r, none, none.getMessage());
            }
            return false;
        }

        private String build(Request r) {
            return buildProblem(r);
        }

        private String game(Request r) {
            if (game == null) {
                if (gameInstallable) return "the workspace has no game";
                http.listener.warning("The game version of the workspace is not known; taking it to satisfy "
                        + r.source + (r.range == null ? "" : " " + r.range));
                return null;
            }
            return gameProblem(r, game, gameHint);
        }

        private boolean select(List<Request> agenda, int i, Request r, Candidate c) throws PackageException {
            String id = c.key;
            if (roleVariants) for (Member m : members.values()) {
                if (c.record && m.candidate.record || !key(m.candidate.manifest.id).equals(key(c.manifest.id))) continue;
                if (clash(c, m.candidate)) {
                    boolean first = failure == null;
                    fail(r, null, c.identity + " " + c.version() + " and " + m.candidate.identity + " "
                            + m.candidate.version() + " are two builds of one package (one read from a tooth.json)");
                    if (first) failure = failure.withRoleFailure(PackageException.RoleFailure.ROLE_BUILD_CLASH);
                    return false;
                }
            }
            Member member = new Member(c, r.explicit);
            if (c == r.local) member.ref = r.localRef;
            members.put(id, member);
            int size = agenda.size();
            if (!noDependencies) for (Map.Entry<String, String> d : c.entry.deps.entrySet()) {
                Request dep = new Request(Source.parse(d.getKey()), d.getValue(), false, false, true, c.identity);
                dep.fitGame = r.fitGame;
                if (roleVariants && isRoleVariant(dep.source.variant)) {
                    Origin o = c.knownOrigin();
                    if (o == null) dep.dependent = c;
                    else dep.toothDependent = o == Origin.TOOTH_JSON;
                }
                agenda.add(dep);
            }
            if (!uninstalling && agenda.size() - size > 1) prefetch(agenda.subList(size, agenda.size()), installed, members.keySet(), true);
            if (search(agenda, i + 1)) return true;
            agenda.subList(size, agenda.size()).clear();
            members.remove(id);
            return false;
        }

        /** A request of a content package (levimc.internal): the member or installed package of its id, never the network. */
        private boolean content(List<Request> agenda, int i, Request r) throws PackageException {
            String identity = key(r.source.identity(r.source.location));
            SemVerCore.Range range = r.range == null ? null : SemVerCore.Range.parse(r.range);
            if (r.source.hasRef()) {
                return refuse(r, r.source.location + " is an internal content package, which has no versions to pick");
            }
            Member m = members.get(identity);
            if (m != null) {
                if (range != null && !range.matches(m.candidate.version())) {
                    return refuse(r, "its package " + m.candidate.identity + " " + m.candidate.version() + " is already selected");
                }
                boolean was = m.explicit;
                m.explicit |= r.explicit;
                if (search(agenda, i + 1)) return true;
                m.explicit = was;
                return false;
            }
            Candidate c = installed.get(identity);
            if (c == null || range != null && !range.matches(c.version())) {
                return refuse(r, r.source.location + " is an internal content package that is not installed"
                        + (c == null ? "" : " in a version of " + r.range) + "; it is never downloaded, so import it again");
            }
            return select(agenda, i, r, c);
        }

        private boolean refuse(Request r, String why) throws PackageException {
            if (r.neededBy == null) throw new PackageException(PackageException.Kind.NO_PACKAGE_FOUND, r.source.toString(), why);
            return fail(r, null, why);
        }

        private boolean standsIn(Candidate c, Request r) throws PackageException {
            if (r.neededBy != null && c.installed) {
                // lip-workspace(7), "Installed packages": an installed package satisfies a dependency with or without a ref.
                if (satisfies(c, r)) return true;
                return uninstalling && r.inRange(c.version()) && (c.key.equals(key(r.source.identity(r.source.location)))
                        || r.toothDependent && c.source.variant.equals(roleCanonical(r.source.variant))
                        && key(c.manifest.id).equals(key(r.source.location)) && c.origin() == Origin.PACKAGE_FILE);
            }
            return satisfies(c, r) && (!c.source.hasRef() || r.source.hasRef() || tagSatisfies(c.source, r)
                    || resolve(r.source, r.range, r.fresh, r.toothDependent).get(0) != null);
        }

        private boolean tagSatisfies(Source s, Request r) {
            return s.version != null && (r.range == null || SemVerCore.Range.parse(r.range).matches(s.version));
        }

        private boolean fail(Request r, PackageException cause, String why) {
            if (failure == null) {
                PackageException.Kind kind = cause != null && cause.kind == PackageException.Kind.NETWORK
                        ? PackageException.Kind.NETWORK : PackageException.Kind.UNSATISFIABLE;
                String what = r.source + (r.range == null ? "" : " " + r.range) + (r.neededBy == null ? "" : " (needed by " + r.neededBy + ")");
                failure = new PackageException(kind, r.source.toString(), "Cannot satisfy " + what + ": " + why, cause);
            }
            return false;
        }
    }

    /** The domain of internal content packages that no repository holds (lip-package(7)). */
    static final String INTERNAL = "levimc.internal/";

    static boolean isContent(Source s) {
        return s.kind == Source.Kind.REPO && isContentId(s.location);
    }

    static boolean isContentId(String id) {
        return key(id).startsWith(INTERNAL);
    }

    /**
     * The packages that an uninstall keeps (lip-workspace(7), "Operations"), in the order of {@code installed}: those
     * reachable from the roots over recorded dependencies, each satisfied by the installed package of its identity.
     * Null when a reached dependency has no such package.
     */
    List<Member> reachable(List<Candidate> installed, Set<String> roots) throws PackageException {
        Map<String, Candidate> byId = new HashMap<>();
        for (Candidate c : installed) byId.put(c.key, c);
        Set<String> seen = new HashSet<>();
        Deque<Candidate> todo = new ArrayDeque<>();
        for (Candidate c : installed) if (roots.contains(c.key) && seen.add(c.key)) todo.add(c);
        while (!todo.isEmpty()) {
            PackageException.checkCancel(cancel);
            Candidate c = todo.pop();
            for (Map.Entry<String, String> d : c.entry.deps.entrySet()) {
                Request r = new Request(Source.parse(d.getKey()), d.getValue(), false, false, true, c.identity);
                if (Virtual.is(r.source)) continue;
                Candidate to = recorded(byId, c, r);
                if (to == null) return null;
                if (seen.add(to.key)) todo.add(to);
            }
        }
        List<Member> out = new ArrayList<>();
        for (Candidate c : installed) if (seen.contains(c.key)) out.add(new Member(c, roots.contains(c.key)));
        return out;
    }

    private Candidate recorded(Map<String, Candidate> byId, Candidate from, Request r) {
        Candidate exact = byId.get(key(r.source.identity(r.source.location)));
        if (exact != null && !r.inRange(exact.version())) exact = null;
        if (!roleVariants || !isRoleVariant(r.source.variant)) return exact;
        Candidate other = byId.get(key(r.source.withVariant(roleCanonical(r.source.variant)).identity(r.source.location)));
        if (other == null || !r.inRange(other.version())) return exact;
        // Only one installed package can satisfy it: no archive is read to decide.
        if (exact == null && (from.knownOrigin() == null || other.knownOrigin() == null)) {
            Origin a = from.knownOrigin(), b = other.knownOrigin();
            if (a != null && a != Origin.TOOTH_JSON || b != null && b != Origin.PACKAGE_FILE) return null;
            return other;
        }
        return Candidate.origins(from, Origin.TOOTH_JSON, other, Origin.PACKAGE_FILE) ? other : exact;
    }

    private List<Member> order(Map<String, Member> members) {
        List<String> ids = new ArrayList<>(members.keySet());
        Map<String, List<String>> edges = dependencies(members.values());
        List<Member> out = new ArrayList<>();
        for (String id : order(ids, edges)) out.add(members.get(id));
        return out;
    }

    static Map<String, List<String>> dependencies(Collection<Member> members) {
        Map<String, Member> byId = new LinkedHashMap<>();
        for (Member m : members) byId.put(m.candidate.key, m);
        Map<String, List<String>> edges = new HashMap<>();
        for (Map.Entry<String, Member> m : byId.entrySet()) {
            Candidate from = m.getValue().candidate;
            List<String> to = new ArrayList<>();
            for (Map.Entry<String, String> d : from.entry.deps.entrySet()) {
                Request r;
                try {
                    r = new Request(Source.parse(d.getKey()), d.getValue(), false, false, true, from.identity);
                } catch (PackageException e) {
                    continue;
                }
                if (Virtual.is(r.source)) continue;
                String id = key(r.source.identity(r.source.location));
                Member exact = byId.get(id);
                if (exact != null && (satisfies(exact.candidate, r)
                        || (isContent(r.source) || from.uninstalling()) && r.inRange(exact.candidate.version()))) {
                    if (!to.contains(id)) to.add(id);
                }
                if (from.roleVariantsOn() && isRoleVariant(r.source.variant)) {
                    String other = key(r.source.withVariant(roleCanonical(r.source.variant)).identity(r.source.location));
                    Member o = byId.get(other);
                    if (o != null && !to.contains(other) && r.inRange(o.candidate.version())
                            && Candidate.origins(from, Origin.TOOTH_JSON, o.candidate, Origin.PACKAGE_FILE)) {
                        r.toothDependent = true;
                        if (satisfies(o.candidate, r) || from.uninstalling()) to.add(other);
                    }
                }
            }
            edges.put(m.getKey(), to);
        }
        return edges;
    }

    static List<String> order(List<String> ids, Map<String, List<String>> edges) {
        List<String> sorted = new ArrayList<>(ids), out = new ArrayList<>();
        sorted.sort(null);
        for (List<String> to : edges.values()) to.sort(null);
        new Object() {
            final Map<String, Integer> index = new HashMap<>(), low = new HashMap<>();
            final List<String> stack = new ArrayList<>();

            void run() {
                for (String id : sorted) if (!index.containsKey(id)) visit(id);
            }

            void visit(String v) {
                index.put(v, index.size());
                low.put(v, index.get(v));
                stack.add(v);
                for (String w : edges.getOrDefault(v, Collections.<String>emptyList())) {
                    if (!index.containsKey(w)) {
                        visit(w);
                        low.put(v, Math.min(low.get(v), low.get(w)));
                    } else if (stack.contains(w)) {
                        low.put(v, Math.min(low.get(v), index.get(w)));
                    }
                }
                if (low.get(v).equals(index.get(v))) {
                    List<String> scc = new ArrayList<>();
                    String w;
                    do {
                        w = stack.remove(stack.size() - 1);
                        scc.add(w);
                    } while (!w.equals(v));
                    scc.sort(null);
                    out.addAll(scc);
                }
            }
        }.run();
        return out;
    }

    @Override
    public void close() {
        if (ownsMemo) {
            memo.close();
            refs.clear();
            providedVersionLists.clear();
        }
    }
}
