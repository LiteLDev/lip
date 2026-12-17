package org.levimc.lip.engine;

import com.google.gson.JsonElement;

import org.levimc.lip.host.ProgressStage;
import org.levimc.lip.host.ProgressUnit;
import org.levimc.lip.internal.HostInternals;
import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.toml.TextFormats;

import java.io.Closeable;
import java.io.File;
import java.io.IOException;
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
import java.util.regex.Pattern;

/**
 * Resolution for one operation (package 4): the candidates of a source for a range in the
 * environment, read lazily in their order and memoised; mod names; asset archives; and the solving
 * of workspace 3 (depth-first, earlier candidates first, installed packages kept when they still
 * fit) with the installation order of workspace 5. Close it to close the archives it opened.
 */
final class Resolver implements Closeable {
    private static final Pattern MOD_NAME = Pattern.compile("[A-Za-z0-9][A-Za-z0-9._-]*");

    final String side, platform;
    /** The game of the workspace as the host reports it (a build or version); null when there is none or not known. */
    final String game;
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
    /** The candidates of the packages of the state file, by identity, commit and version: their origins are read once. */
    private final Map<String, Candidate> records = new HashMap<>();

    /** The member of a recorded package file that names the file it was read from (state.json(5)). */
    static final String READ_FROM = "x-levilauncher-read-from";

    /** Which file a package file was read from (lip-workspace(7), "Role variants", rule 4). */
    enum Origin { PACKAGE_FILE, TOOTH_JSON, UNREADABLE }

    /** Whether a variant is a role variant: "client" or "client_<y>". */
    static boolean isRoleVariant(String variant) {
        return !roleCanonical(variant).equals(variant);
    }

    /** The variant that rule 1 reads a role variant as: "client" as "", "client_<y>" as "<y>"; any other as itself. */
    static String roleCanonical(String variant) {
        if (variant.equals("client")) return "";
        if (variant.startsWith("client_") && Source.isVariant(variant.substring(7))) return variant.substring(7);
        return variant;
    }

    /** The role variant of a variant: "" is "client", "<y>" is "client_<y>". */
    static String roleOf(String variant) {
        return variant.isEmpty() ? "client" : "client_" + variant;
    }
    final Http http;
    private final Git git;
    private final Map<String, Object> refs = new HashMap<>();
    private final Map<String, Read> reads = new HashMap<>();
    private final Map<String, Candidates> resolved = new HashMap<>();
    private final Map<String, Archive> assets = new HashMap<>();
    private final List<Archive> opened = new ArrayList<>();
    /** Reads the CurseForge API for sources curseforge.com/<project>, or null when this build has no API key. */
    CurseForge.Reader curseForge;
    /** The packages of each CurseForge project read in this operation, or the failure to read it. */
    private final Map<String, Object> curseForgeProjects = new HashMap<>();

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

    /** ASCII lowercase: how ids, identities, dependency keys and mod names compare. */
    static String key(String s) {
        return s.toLowerCase(Locale.ROOT);
    }

    /** A package with its selected entry (package 4). */
    final class Candidate {
        final Source source;
        final Manifest manifest;
        final Manifest.Entry entry;
        /** The commit of a remote repository's archive (lowercase), else null. */
        final String commit;
        final String identity;
        private Archive archive;
        /** The mod name of each mcmod asset, in order; null until read. */
        private List<String> modNames;
        /** Whether it is a package of the state file, whose origin is read from its record ({@link #origin}). */
        boolean record;
        /** The file its package file was read from; null until known. */
        private Origin origin;
        /** Whether {@link #origin} was read from the archive of a record (the state file then marks it). */
        boolean originRead;

        Candidate(Source source, Manifest manifest, Manifest.Entry entry, String commit, Archive archive) {
            this.source = source;
            this.manifest = manifest;
            this.entry = entry;
            this.commit = commit;
            this.identity = source.identity(manifest.id);
            this.archive = archive;
        }

        /** The archive of the package (for a package of the state file: as its source names it now). */
        Archive archive() throws PackageException {
            if (archive == null) {
                Read r = read(source, commit, isCurseForge(source) ? version() : null, false);
                if (r.archive == null && r.manifest != null) r.archive = git.archive(source.location, commit, source.toString());
                if (r.archive == null) throw r.failure.withArgument(source.toString());
                archive = r.archive;
            }
            return archive;
        }

        /** The mod name (package 4), or null for a file package; unreadable is {@code INVALID_PACKAGE}. */
        String modName() throws PackageException {
            List<String> names = modNames();
            return names.isEmpty() ? null : names.get(0);
        }

        /**
         * The mod names of its mcmod assets, in order (several only for a modpack entry); unreadable or repeated is
         * {@code INVALID_PACKAGE}.
         */
        List<String> modNames() throws PackageException {
            if (modNames == null) {
                List<String> names = new ArrayList<>();
                for (Manifest.Asset a : entry.mcmods()) {
                    JsonElement name = null;
                    try {
                        byte[] m = asset(this, a).read("manifest.json");
                        JsonElement v = m == null ? null : TextFormats.parseJson(m);
                        if (v != null && v.isJsonObject()) name = v.getAsJsonObject().get("name");
                    } catch (IOException | IllegalArgumentException e) {
                        name = null;
                    }
                    if (name == null || !name.isJsonPrimitive() || !name.getAsJsonPrimitive().isString()
                            || !MOD_NAME.matcher(name.getAsString()).matches()) {
                        throw new PackageException(PackageException.Kind.INVALID_PACKAGE, source.toString(),
                                "The mod name of " + identity + " cannot be read from the manifest.json of its mcmod asset"
                                        + (entry.mcmods().size() > 1 ? " (" + a.describe() + ")" : ""));
                    }
                    for (String n : names) {
                        if (key(n).equals(key(name.getAsString()))) {
                            throw new PackageException(PackageException.Kind.INVALID_PACKAGE, source.toString(),
                                    "Two mcmod assets of " + identity + " have the mod name " + n);
                        }
                    }
                    names.add(name.getAsString());
                }
                modNames = Collections.unmodifiableList(names);
            }
            return modNames;
        }

        /** The mod name of the mcmod asset {@code a} of its entry. */
        String modName(Manifest.Asset a) throws PackageException {
            return modNames().get(entry.mcmods().indexOf(a));
        }

        String version() {
            return manifest.version;
        }

        /**
         * The file its package file was read from (lip-workspace(7), "Role variants", rule 4): for a package read now,
         * the file read; for a record of the state file, its {@link #READ_FROM}, else a package file when it is not
         * shaped as a tooth.json reads, else what its archive (the recorded commit, or its local source) has, else
         * {@link Origin#UNREADABLE} (taken as written).
         */
        Origin origin() {
            if (origin != null) return origin;
            if (!record) return origin = manifest.packageFile.equals(ToothCompat.FILE) ? Origin.TOOTH_JSON : Origin.PACKAGE_FILE;
            JsonElement marker = manifest.json.get(READ_FROM);
            if (marker != null) {
                boolean tooth = marker.isJsonPrimitive() && ToothCompat.FILE.equals(marker.getAsString());
                return origin = tooth ? Origin.TOOTH_JSON : Origin.PACKAGE_FILE;
            }
            // CurseForge has no tooth.json: its package files are made from its files.
            if (!shapedDerived(manifest) || isCurseForge(source)) return origin = Origin.PACKAGE_FILE;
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

        /** Whether it is read from a tooth.json, with the role variants on. */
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

    /**
     * Whether a package file has only what a tooth.json is read as for this environment: no other top-level member
     * than format, id, version, info and variants, and one entry per variant, of the environment, without an mcmod
     * asset (lip-workspace(7), "Role variants", rule 4).
     */
    private boolean shapedDerived(Manifest m) {
        for (String k : m.json.keySet()) {
            if (!k.equals("format") && !k.equals("id") && !k.equals("version") && !k.equals("info") && !k.equals("variants")) return false;
        }
        JsonElement variants = m.json.get("variants");
        if (variants == null || !variants.isJsonObject()) return false;
        for (Map.Entry<String, JsonElement> v : variants.getAsJsonObject().entrySet()) {
            if (!v.getValue().isJsonArray() || v.getValue().getAsJsonArray().size() != 1) return false;
            Manifest.Entry e = m.entry(v.getKey(), side, platform);
            if (e == null || !e.mcmods().isEmpty()) return false;
        }
        return true;
    }

    /**
     * The file that the record {@code p} is now known to be read from, for the state file to mark it
     * ({@link #READ_FROM}): when the operation read it from its archive; else null.
     */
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
                            : "the variant \"" + p.variant + "\"") + " for the side " + side + " and the platform " + platform + ". If you passed --platform, pass the platform the workspace was installed for instead.");
        }
        Candidate c = new Candidate(Source.parse(p.ref), p.manifest, e, p.commit, null);
        c.record = true;
        List<String> names = modNames(p.files);
        if (!e.mcmods().isEmpty() && names.size() == e.mcmods().size()) c.modNames = Collections.unmodifiableList(names);
        records.put(recordKey(p), c);
        return c;
    }

    /** The mod name of installed files: the mcmod asset writes its manifest.json to {@code mods/<mod name>/}. */
    static String modName(List<String> files) {
        List<String> names = modNames(files);
        return names.isEmpty() ? null : names.get(0);
    }

    /** The mod names of installed files, in the order written (a modpack writes a mod per mcmod asset). */
    static List<String> modNames(List<String> files) {
        List<String> out = new ArrayList<>();
        for (String f : files) {
            String[] parts = f.split("/");
            if (parts.length == 3 && parts[0].equals("mods") && parts[2].equals("manifest.json") && MOD_NAME.matcher(parts[1]).matches()
                    && !out.contains(parts[1])) {
                out.add(parts[1]);
            }
        }
        return out;
    }

    /**
     * The archive of an asset: the package's own for "self"; for an embedded asset, the file {@code src} of the
     * package's own archive read as a ZIP archive; else the first of its urls that can be obtained.
     */
    Archive asset(Candidate c, Manifest.Asset a) throws PackageException {
        if (a.type.equals("self")) return c.archive();
        if (a.embedded()) {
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
        PackageException failure;
    }

    /** Obtains an archive and reads its package file (memoised); failures that mean "no candidate" are kept in it. */
    private Read read(Source s, String commit, String tagVersion, boolean fresh) throws PackageException {
        String k = s.kind + " " + (s.kind == Source.Kind.REPO ? key(s.location) + "@" + commit + "@" + tagVersion : s.location);
        Read r = fresh ? null : reads.get(k);
        if (r != null) return r;
        r = new Read();
        try {
            Archive a;
            if (isCurseForge(s)) {
                byte[] file = tagVersion == null ? null : curseForgeProject(s).packageFile(tagVersion);
                if (file == null) throw notPackage(s, s.location + " has no version " + tagVersion + " (any more)");
                a = CurseForge.archive(file);
            } else if (s.kind == Source.Kind.REPO) {
                a = git.archive(s.location, commit, s.toString());
            } else if (s.kind == Source.Kind.URL) {
                a = http.zip(s.location, fresh, s.toString());
            } else if (new File(s.location).exists()) {
                a = Archive.local(new File(s.location));
            } else {
                throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, s.toString(), s.location + " does not exist");
            }
            opened.add(a);
            r.archive = a;
            a.prefetch(Arrays.asList(Manifest.FILE, ToothCompat.FILE));
            Manifest m = Manifest.read(a.read(Manifest.FILE), a.read(ToothCompat.FILE), side, platform, tagVersion);
            if (s.kind == Source.Kind.REPO && !key(m.id).equals(key(s.location))) {
                throw notPackage(s, "its id " + m.id + " is not " + s.location);
            }
            if (tagVersion != null && m.packageFile.equals(Manifest.FILE) && !m.version.equals(tagVersion)) {
                throw notPackage(s, "its version " + m.version + " is not the tag version " + tagVersion);
            }
            r.manifest = m;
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

    /** Whether a source names the packages of a CurseForge project ({@link CurseForge}): in no repository, no commit. */
    static boolean isCurseForge(Source s) {
        return s.kind == Source.Kind.REPO && CurseForge.is(s.location);
    }

    /** The packages of the CurseForge project of a source, read once per operation. */
    private CurseForge.Project curseForgeProject(Source s) throws PackageException {
        String k = key(s.location);
        Object v = curseForgeProjects.get(k);
        if (v == null) {
            try {
                v = CurseForge.load(s.location, curseForge, platform, game);
            } catch (PackageException e) {
                if (e.kind != PackageException.Kind.NETWORK && e.kind != PackageException.Kind.INVALID_PACKAGE) throw e;
                v = e;
            }
            curseForgeProjects.put(k, v);
        }
        if (v instanceof PackageException) throw (PackageException) v;
        return (CurseForge.Project) v;
    }

    /** Keeps an archive open until the resolver closes (the .mcpack files of an .mcaddon). */
    void hold(Archive a) {
        opened.add(a);
    }

    /** The archives that reads still hold (tests: resolving many tags keeps memory bounded). */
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

    /** Resolve(source, range, environment); {@code fresh} downloads a URL again (workspace 5). */
    Candidates resolve(Source s, String range, boolean fresh) throws PackageException {
        return resolve(s, range, fresh, false);
    }

    /**
     * {@link #resolve(Source, String, boolean)}; {@code toothDependent}: a dependency on a role variant of a package
     * read from a tooth.json, which a release read from a package file satisfies with the variant that rule 1 reads
     * the role variant as (lip-workspace(7), "Role variants").
     */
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
        /** Whether an entryless release was read from a package file, and whether one from a tooth.json. */
        private boolean entrylessFile, entrylessTooth;
        private PackageException failure;
        /** Rule 1 of "Role variants" applies ({@link Resolver#resolve(Source, String, boolean, boolean)}). */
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
            } else if (isCurseForge(s)) {
                if (s.branch != null || s.tag != null || s.rev != null) {
                    throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, s.toString(), "A package of"
                            + " CurseForge is installed by version only (e.g. '" + s.location + "@1234567.0.0', the version"
                            + " of the file 1234567), not by branch, tag or commit.");
                }
                try {
                    for (SemVerCore v : curseForgeProject(s).versions) {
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

        /** The candidate at {@code i}, or null past the last. */
        Candidate get(int i) throws PackageException {
            while (loaded.size() <= i && next < archives.size()) {
                String[] a = archives.get(next++);
                Http.progress(http.listener, "resolve:" + source, ProgressStage.RESOLVE, source.toString(), ProgressUnit.PACKAGES,
                        next - 1, archives.size(), false);
                Read r = read(source, a[0], a[1], fresh);
                // Rule 1: a release read from a package file is read with the role stripped ("X#client" as "X").
                Source as = toothDependent && r.manifest != null && !r.manifest.packageFile.equals(ToothCompat.FILE)
                        ? source.withVariant(roleCanonical(source.variant)) : source;
                Manifest.Entry e = r.manifest == null ? null : r.manifest.entry(as.variant, side, platform);
                if (r.manifest == null) failure = r.failure;
                else if (e == null) {
                    entryless = true;
                    if (r.manifest.packageFile.equals(ToothCompat.FILE)) entrylessTooth = true;
                    else entrylessFile = true;
                }
                else if (range == null || range.matches(r.manifest.version)) {
                    loaded.add(new Candidate(as, r.manifest, e, a[0], r.archive));
                    continue;
                }
                // A git archive (its file list) is kept only for candidates; Candidate.archive() fetches it again.
                if (source.kind == Source.Kind.REPO && !isCurseForge(source)) r.archive = null;
            }
            return i < loaded.size() ? loaded.get(i) : null;
        }

        /** Why there is no candidate (after {@code get(0)} gave null). */
        PackageException none() {
            String what = source + (rangeText == null ? "" : " " + rangeText);
            if (entryless) {
                PackageException e = new PackageException(PackageException.Kind.NO_ENTRY_FOR_ENVIRONMENT, source.toString(),
                        "No package of " + what + " has an entry for the side " + side + " and the platform " + platform);
                // A role variant that its releases do not have (lip-workspace(7), "Role variants").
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

    /** A request or dependency to satisfy (workspace 3). */
    static final class Request {
        final Source source;
        final String range;
        final boolean explicit;
        /** Download a URL again (an update target). */
        final boolean fresh;
        /** Prefer the installed package of the identity when it satisfies this request (cli 5.1). */
        final boolean keep;
        /** The package whose dependency this is, or null for a request. */
        final String neededBy;
        /**
         * An installed content package of a mod that a package of the operation replaces: when a package selected
         * before it has its mod name, it is left out (uninstalled) instead of failing the operation.
         */
        boolean replaceable;
        /** A dependency on a role variant of a package read from a tooth.json (rule 1 of "Role variants"). */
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

    /**
     * The package that rule 2 of "Role variants" takes a candidate as a build of: "X" for a role variant "X#client"
     * read from a tooth.json, and for "X" read from a package file; null otherwise, without the role variants, and for
     * a record whose origin cannot be read.
     */
    String clashKey(Candidate c) {
        if (!roleVariants) return null;
        Origin o = c.origin();
        boolean role = isRoleVariant(c.source.variant);
        if (o == Origin.TOOTH_JSON && role) return key(c.source.withVariant(roleCanonical(c.source.variant)).identity(c.manifest.id));
        if (o == Origin.PACKAGE_FILE && !role) return key(c.identity);
        return null;
    }

    /** A package of the solution. */
    static final class Member {
        final Candidate candidate;
        boolean explicit;

        Member(Candidate candidate, boolean explicit) {
            this.candidate = candidate;
            this.explicit = explicit;
        }
    }

    /** Whether {@code c} is a candidate of {@code r} or stands in for one (workspace 3). */
    static boolean satisfies(Candidate c, Request r) {
        Source a = c.source, b = r.source;
        SemVerCore.Range range = r.range == null ? null : SemVerCore.Range.parse(r.range);
        if (r.range != null && (range == null || !range.matches(c.version()))) return false;
        if (a.kind != b.kind) return false;
        if (!a.variant.equals(b.variant)) {
            // Rule 1: a package read from a package file of the variant that the role variant is read as.
            if (!r.toothDependent || !a.variant.equals(roleCanonical(b.variant)) || c.origin() != Origin.PACKAGE_FILE) return false;
        }
        if (a.kind != Source.Kind.REPO) return a.location.equals(b.location);
        return key(a.location).equals(key(b.location)) && (!b.hasRef() || refKey(a).equals(refKey(b)));
    }

    private static String refKey(Source s) {
        return s.version != null ? "v" + s.version : s.branch != null ? "b" + s.branch : s.tag != null ? "t" + s.tag : "r" + s.rev;
    }

    /**
     * A set of packages satisfying workspace 3 for {@code requests}, in installation order. {@code installed}
     * are the packages of the state file, kept by requests with {@link Request#keep} and by dependencies.
     */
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

    /** A request of the game that the solution has, and whether the game of the workspace satisfies it. */
    static final class GameNeed {
        final Request request;
        final boolean satisfied;

        GameNeed(Request request, boolean satisfied) {
            this.request = request;
            this.satisfied = satisfied;
        }
    }

    /** The requests of the game of the last solution ({@link #solve}), in the order they were met. */
    final List<GameNeed> gameNeeds = new ArrayList<>();

    private final class Search {
        final List<GameNeed> needs = gameNeeds;
        final Map<String, Member> members = new LinkedHashMap<>();
        final Map<String, String> mods = new HashMap<>();
        final Map<String, Candidate> installed = new HashMap<>();
        PackageException failure;

        boolean search(List<Request> agenda, int i) throws PackageException {
            if (i == agenda.size()) return true;
            Request r = agenda.get(i);
            if (Virtual.is(r.source)) {
                // The game is virtual: the game of the workspace satisfies it, and nothing is resolved for it. When it
                // does not, a host that can install the game is asked to, before the transaction.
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
                // An argument of update that names the game asks for the newest game that satisfies every request.
                needs.add(new GameNeed(r, why == null && !(r.fresh && r.neededBy == null)));
                if (search(agenda, i + 1)) return true;
                needs.remove(needs.size() - 1);
                return false;
            }
            if (isContent(r.source)) {
                // Content of the launcher (levimc.internal) is never fetched: only the installed copy satisfies it.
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
            Candidates cs = null; // resolved only when the installed package does not do (no network then)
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

        /**
         * Null when the build that {@code r}, a request of the game, asks for is one the side has, else why not: the
         * variant is "windows" or "linux" (lip-package(7), "Dependency kinds"), and the client takes only "".
         */
        private String build(Request r) {
            String variant = Virtual.checkVariant(r.source.location, r.source.variant);
            if (variant != null) return variant;
            if (Manifest.SIDE_CLIENT.equals(side) && !r.source.variant.isEmpty()) {
                return "the client has no build \"" + r.source.variant + "\" of the game; it is one of the server";
            }
            return null;
        }

        /**
         * Null when the game of the workspace satisfies {@code r}, a request of the game (lip-package(7), "Dependency
         * kinds"), else why not. Without a game, it is satisfied only when the host cannot install one (with a warning).
         */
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

        /**
         * Adds the candidate {@code c} for the request at {@code i} with its dependencies and searches on; false (it
         * left again, the failure recorded) when that finds no solution.
         */
        private boolean select(List<Request> agenda, int i, Request r, Candidate c) throws PackageException {
            String id = key(c.identity);
            for (String name : c.modNames()) {
                String other = mods.get(key(name));
                if (other == null) continue;
                if (r.replaceable) {
                    // A mod placed by hand, adopted as content, gives way to the package that installs it now.
                    http.listener.info(members.get(other).candidate.identity + " replaces " + c.identity
                            + ", which has its mod name " + name);
                    return search(agenda, i + 1);
                }
                return fail(r, null, c.identity + " has the mod name " + name + " of " + members.get(other).candidate.identity);
            }
            for (Member m : members.values()) {
                // Rule 2: a tooth.json "X#client" and a package file's "X" are two builds of one package.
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
            for (String name : c.modNames()) mods.put(key(name), id);
            int size = agenda.size();
            if (!noDependencies) for (Map.Entry<String, String> d : c.entry.deps.entrySet()) {
                Request dep = new Request(Source.parse(d.getKey()), d.getValue(), false, false, true, c.identity);
                dep.toothDependent = roleVariants && isRoleVariant(dep.source.variant) && c.fromTooth();
                agenda.add(dep);
            }
            if (search(agenda, i + 1)) return true;
            agenda.subList(size, agenda.size()).clear();
            members.remove(id);
            for (String name : c.modNames()) mods.remove(key(name));
            return false;
        }

        /** A request of a content package (levimc.internal): the member or installed package of its id, never the network. */
        private boolean content(List<Request> agenda, int i, Request r) throws PackageException {
            String identity = key(r.source.identity(r.source.location));
            SemVerCore.Range range = r.range == null ? null : SemVerCore.Range.parse(r.range);
            if (r.source.hasRef()) {
                return refuse(r, r.source.location + " is content of this launcher, which has no versions to pick");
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
                return refuse(r, r.source.location + " is content of this launcher that is not installed"
                        + (c == null ? "" : " in a version of " + r.range) + "; it is never downloaded, so import it again");
            }
            return select(agenda, i, r, c);
        }

        /** A failure of a request: thrown for a package argument, else recorded. */
        private boolean refuse(Request r, String why) throws PackageException {
            if (r.neededBy == null) throw new PackageException(PackageException.Kind.NO_PACKAGE_FOUND, r.source.toString(), why);
            return fail(r, null, why);
        }

        /**
         * {@link #satisfies}, and a package of a ref stands in only when the request has a candidate (workspace 3).
         * A package of {@code @<version>} is itself a candidate of the request: the archive of the version tag
         * {@code v<version>}, with the variant's entry (package 4), when that tag's version satisfies the range
         * too (package 4, step 1); so it needs no resolving (and no network).
         */
        private boolean standsIn(Candidate c, Request r) throws PackageException {
            return satisfies(c, r) && (!c.source.hasRef() || r.source.hasRef() || tagSatisfies(c.source, r)
                    || resolve(r.source, r.range, r.fresh, r.toothDependent).get(0) != null);
        }

        private boolean tagSatisfies(Source s, Request r) {
            return s.version != null && (r.range == null || SemVerCore.Range.parse(r.range).matches(s.version));
        }

        /** Records the first failure (the deepest point the search reached first); returns false. */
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

    /** The domain of the packages the launcher defines itself and no repository holds (lip-package(7)). */
    static final String INTERNAL = "levimc.internal/";

    /** Whether a source names a content package of the launcher ({@code levimc.internal/...}), never fetched. */
    static boolean isContent(Source s) {
        return s.kind == Source.Kind.REPO && key(s.location).startsWith(INTERNAL);
    }

    /** Installation order (workspace 5): dependencies first; a cycle in ascending lowercase identity. */
    private List<Member> order(Map<String, Member> members) {
        List<String> ids = new ArrayList<>(members.keySet());
        Map<String, List<String>> edges = dependencies(members.values());
        List<Member> out = new ArrayList<>();
        for (String id : order(ids, edges)) out.add(members.get(id));
        return out;
    }

    /**
     * The dependency graph of the packages {@code members}: the lowercase identity of each to those of the members
     * that satisfy one of its dependencies.
     */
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

    /**
     * The lowercase identities {@code ids} in installation order, {@code edges} mapping each to the ones it
     * depends on (Tarjan's strongly connected components; a component in ascending order).
     */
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
        for (Archive a : opened) a.close();
        opened.clear();
        assets.clear();
        reads.clear();
    }
}
