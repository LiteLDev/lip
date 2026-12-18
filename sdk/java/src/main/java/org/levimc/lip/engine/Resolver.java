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
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;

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
    private final Map<String, Object> refs = new HashMap<>();
    private final Map<String, Object> providedVersionLists = new HashMap<>();
    private final Map<String, Read> reads = new HashMap<>();
    private final Map<String, Candidates> resolved = new HashMap<>();
    private final Map<String, Archive> assets = new HashMap<>();
    private final List<Closeable> opened = new ArrayList<>();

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
        private Archive archive;
        /** True when read from a local package file (*.toml) that has no archive of files. */
        final boolean localPackageFile;
        /** True when returned by SourceProvider.readLocal with localStore=true (must be persisted to .lip/local). */
        final boolean localStore;
        /** Raw manifest bytes when localStore=true, for constructing the .lip/local archive. */
        final byte[] rawManifest;
        /** Whether it is a package of the state file, whose origin is read from its record ({@link #origin}). */
        boolean record;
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
                }
                if (r.archive == null) throw r.failure.withArgument(source.toString());
                archive = r.archive;
            }
            return archive;
        }

        String version() {
            return manifest.version;
        }

        Origin origin() {
            if (origin != null) return origin;
            if (!record) return origin = manifest.packageFile.equals(ToothCompat.FILE) ? Origin.TOOTH_JSON : Origin.PACKAGE_FILE;
            JsonElement marker = manifest.json.get(READ_FROM);
            if (marker != null) {
                boolean tooth = marker.isJsonPrimitive() && ToothCompat.FILE.equals(marker.getAsString());
                return origin = tooth ? Origin.TOOTH_JSON : Origin.PACKAGE_FILE;
            }
            if (!shapedDerived(manifest) || isProvidedSource(source)) return origin = Origin.PACKAGE_FILE;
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

        boolean fromTooth() {
            return roleVariants && origin() == Origin.TOOTH_JSON;
        }

        /**
         * Whether it has the identity, version and commit of {@code p} (workspace 5); a local package also its path, as
         * another archive of the same version (a content package imported again) is other content.
         */
        boolean sameAs(StateFile.Pkg p) {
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
            String k = "src " + System.identityHashCode(own) + " " + a.src;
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
            opened.add(z);
            assets.put(k, z);
            return z;
        }
        PackageException failure = null;
        for (String url : a.urls) {
            Archive cached = assets.get(url);
            if (cached != null) return cached;
            try {
                Archive z = http.zip(url, false, c.identity);
                opened.add(z);
                assets.put(url, z);
                return z;
            } catch (PackageException e) {
                if (!e.kind.equals(PackageException.Kind.NETWORK) && !e.kind.equals(PackageException.Kind.INVALID_PACKAGE)) throw e;
                failure = e;
            }
        }
        throw new PackageException(PackageException.Kind.NETWORK, c.source.toString(),
                "No url of a " + a.type + " asset of " + c.identity + " can be obtained: " + failure.getMessage(), failure);
    }

    private static final class Read {
        Archive archive;
        Manifest manifest;
        boolean localPackageFile;
        boolean localStore;
        byte[] rawManifest;
        PackageException failure;
    }

    /** Obtains an archive and reads its package file (memoised); failures that mean "no candidate" are kept in it. */
    private Read read(Source s, String commit, String tagVersion, boolean fresh) throws PackageException {
        String k = s.kind + " " + (s.kind == Source.Kind.REPO ? key(s.location) + "#" + s.variant + "@" + commit + "@" + tagVersion : s.location);
        Read r = fresh ? null : reads.get(k);
        if (r != null) return r;
        r = new Read();
        try {
            if (isProvidedSource(s)) {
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
                opened.add(a);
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
                opened.add(a);
                r.archive = a;
                a.prefetch(Arrays.asList(Manifest.FILE, ToothCompat.FILE));
                Manifest m = Manifest.read(a.read(Manifest.FILE), a.read(ToothCompat.FILE), side, platform, tagVersion);
                if (!key(m.id).equals(key(s.location))) {
                    throw notPackage(s, "its id " + m.id + " is not " + s.location);
                }
                if (tagVersion != null && m.packageFile.equals(Manifest.FILE) && !m.version.equals(tagVersion)) {
                    throw notPackage(s, "its version " + m.version + " is not the tag version " + tagVersion);
                }
                r.manifest = m;
            } else if (s.kind == Source.Kind.URL) {
                Archive a = http.zip(s.location, fresh, s.toString());
                opened.add(a);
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
            http.listener.warning(s + (commit == null ? "" : " at " + commit) + ": " + r.failure.getMessage());
        }
        reads.put(k, r);
        return r;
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
            opened.add(a);
            r.archive = a;
            r.manifest = m;
            r.localPackageFile = true;
            return;
        }
        if (local.isFile() && lower.endsWith(".mcmodpack")) {
            Archive a = Archive.zip(local);
            opened.add(a);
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
            nativeArchive = Archive.local(local);
        } catch (PackageException notZip) {
            if (notZip.kind != PackageException.Kind.INVALID_PACKAGE) throw notZip;
        }
        if (nativeArchive != null) {
            if (nativeArchive.isFile(Manifest.FILE) || nativeArchive.isFile(ToothCompat.FILE)) {
                opened.add(nativeArchive);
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
                opened.add(a);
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
        if (c != null) opened.add(c);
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
            try {
                Http.progress(http.listener, "resolve:" + repo, ProgressStage.RESOLVE, repo, ProgressUnit.PACKAGES, 0, 0, false);
                v = git.lsRefs(repo);
            } catch (PackageException e) {
                if (e.kind != PackageException.Kind.NETWORK) throw e;
                v = e;
            }
            refs.put(key(repo), v);
            Http.progress(http.listener, "resolve:" + repo, ProgressStage.RESOLVE, repo, ProgressUnit.PACKAGES, 1, 1, true);
        }
        if (v instanceof PackageException) throw (PackageException) v;
        @SuppressWarnings("unchecked") List<Git.Ref> list = (List<Git.Ref>) v;
        return list;
    }

    /** The SemVer versions of a SourceProvider-handled location (memoised for the operation). */
    private List<SemVerCore> providedVersions(Source s) throws PackageException {
        String k = key(s.location) + "#" + s.variant;
        Object v = providedVersionLists.get(k);
        if (v == null) {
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
            Http.progress(http.listener, "resolve:" + s.location, ProgressStage.RESOLVE, s.location, ProgressUnit.PACKAGES, 1, 1, true);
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
                    selectRefs(refs(s.location));
                } catch (PackageException e) {
                    failure = e;
                }
            }
        }

        private void selectRefs(List<Git.Ref> refs) {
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

        Candidate get(int i) throws PackageException {
            while (loaded.size() <= i && next < archives.size()) {
                String[] a = archives.get(next++);
                Http.progress(http.listener, "resolve:" + source, ProgressStage.RESOLVE, source.toString(), ProgressUnit.PACKAGES,
                        next - 1, archives.size(), false);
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

        Request(Source source, String range, boolean explicit, boolean fresh, boolean keep, String neededBy) {
            this.source = source;
            this.range = range;
            this.explicit = explicit;
            this.fresh = fresh;
            this.keep = keep;
            this.neededBy = neededBy;
        }
    }

    String clashKey(Candidate c) {
        if (!roleVariants) return null;
        Origin o = c.origin();
        boolean role = isRoleVariant(c.source.variant);
        if (o == Origin.TOOTH_JSON && role) return key(c.source.withVariant(roleCanonical(c.source.variant)).identity(c.manifest.id));
        if (o == Origin.PACKAGE_FILE && !role) return key(c.identity);
        return null;
    }

    static final class Member {
        final Candidate candidate;
        boolean explicit;

        Member(Candidate candidate, boolean explicit) {
            this.candidate = candidate;
            this.explicit = explicit;
        }
    }

    static boolean satisfies(Candidate c, Request r) {
        Source a = c.source, b = r.source;
        SemVerCore.Range range = r.range == null ? null : SemVerCore.Range.parse(r.range);
        if (r.range != null && (range == null || !range.matches(c.version()))) return false;
        if (a.kind != b.kind) return false;
        if (!a.variant.equals(b.variant)) {
            if (!r.toothDependent || !a.variant.equals(roleCanonical(b.variant)) || c.origin() != Origin.PACKAGE_FILE) return false;
        }
        if (a.kind != Source.Kind.REPO) return a.location.equals(b.location);
        return key(a.location).equals(key(b.location)) && (!b.hasRef() || refKey(a).equals(refKey(b)));
    }

    private static String refKey(Source s) {
        return s.version != null ? "v" + s.version : s.branch != null ? "b" + s.branch : s.tag != null ? "t" + s.tag : "r" + s.rev;
    }

    List<Member> solve(List<Request> requests, List<Candidate> installed) throws PackageException {
        gameNeeds.clear();
        Search s = new Search();
        for (Candidate c : installed) s.installed.put(key(c.identity), c);
        List<Request> agenda = new ArrayList<>();
        for (Request r : requests) if (r.source.hasRef()) agenda.add(r);
        for (Request r : requests) if (!r.source.hasRef()) agenda.add(r);
        if (!s.search(agenda, 0)) throw s.failure;
        return order(s.members);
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
            if (isContent(r.source)) {
                return content(agenda, i, r);
            }
            for (Member m : members.values()) {
                if (!standsIn(m.candidate, r)) continue;
                boolean was = m.explicit;
                m.explicit |= r.explicit;
                if (search(agenda, i + 1)) return true;
                m.explicit = was;
                return false;
            }
            String staticIdentity = r.source.kind == Source.Kind.REPO ? key(r.source.identity(r.source.location)) : null;
            if (staticIdentity != null && members.containsKey(staticIdentity)) {
                return fail(r, null, "it needs another package of the identity " + members.get(staticIdentity).candidate.identity);
            }
            Candidate keep = null;
            if (r.keep) for (Candidate c : installed.values()) if (standsIn(c, r)) keep = c;
            Candidates cs = null;
            int tried = 0;
            for (int k = keep == null ? 0 : -1; ; k++) {
                if (k >= 0 && cs == null) cs = resolve(r.source, r.range, r.fresh, r.toothDependent);
                Candidate c = k < 0 ? keep : cs.get(k);
                if (c == null) break;
                if (k >= 0 && keep != null && c.version().equals(keep.version()) && key(c.identity).equals(key(keep.identity))) continue;
                tried++;
                String id = key(c.identity);
                if (members.containsKey(id)) {
                    fail(r, null, "its package " + c.identity + " is already selected from " + members.get(id).candidate.source);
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
            String variant = Virtual.checkVariant(r.source.location, r.source.variant);
            if (variant != null) return variant;
            if (Manifest.SIDE_CLIENT.equals(side) && !r.source.variant.isEmpty()) {
                return "the client has no build \"" + r.source.variant + "\" of the game; it is one of the server";
            }
            return null;
        }

        private String game(Request r) {
            if (game == null) {
                if (gameInstallable) return "the workspace has no game";
                http.listener.warning("The game version of the workspace is not known; taking it to satisfy "
                        + r.source + (r.range == null ? "" : " " + r.range));
                return null;
            }
            if (!r.source.variant.isEmpty() && !gameHint.isEmpty() && !gameHint.equals(r.source.variant)) {
                return "the game of the workspace is the build " + gameHint + " of the server, not " + r.source.variant;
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

        private boolean select(List<Request> agenda, int i, Request r, Candidate c) throws PackageException {
            String id = key(c.identity);
            for (Member m : members.values()) {
                if (!key(m.candidate.manifest.id).equals(key(c.manifest.id)) || c.record && m.candidate.record) continue;
                String a = clashKey(c), b = a == null ? null : clashKey(m.candidate);
                if (a != null && a.equals(b)) {
                    boolean first = failure == null;
                    fail(r, null, c.identity + " " + c.version() + " and " + m.candidate.identity + " "
                            + m.candidate.version() + " are two builds of one package (one read from a tooth.json)");
                    if (first) failure = failure.withRoleFailure(PackageException.RoleFailure.ROLE_BUILD_CLASH);
                    return false;
                }
            }
            members.put(id, new Member(c, r.explicit));
            int size = agenda.size();
            if (!noDependencies) for (Map.Entry<String, String> d : c.entry.deps.entrySet()) {
                Request dep = new Request(Source.parse(d.getKey()), d.getValue(), false, false, true, c.identity);
                dep.toothDependent = roleVariants && isRoleVariant(dep.source.variant) && c.fromTooth();
                agenda.add(dep);
            }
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
        return s.kind == Source.Kind.REPO && key(s.location).startsWith(INTERNAL);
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
        for (Member m : members) byId.put(key(m.candidate.identity), m);
        Map<String, List<String>> edges = new HashMap<>();
        for (Map.Entry<String, Member> m : byId.entrySet()) {
            List<String> to = new ArrayList<>();
            for (Map.Entry<String, String> d : m.getValue().candidate.entry.deps.entrySet()) {
                Request r;
                try {
                    r = new Request(Source.parse(d.getKey()), d.getValue(), false, false, true, null);
                } catch (PackageException e) {
                    continue;
                }
                r.toothDependent = isRoleVariant(r.source.variant) && m.getValue().candidate.fromTooth();
                for (Map.Entry<String, Member> other : byId.entrySet()) {
                    if (satisfies(other.getValue().candidate, r) && !to.contains(other.getKey())) to.add(other.getKey());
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
        for (Closeable c : opened) {
            try {
                c.close();
            } catch (IOException ignored) {
            }
        }
        opened.clear();
        assets.clear();
        reads.clear();
    }
}
