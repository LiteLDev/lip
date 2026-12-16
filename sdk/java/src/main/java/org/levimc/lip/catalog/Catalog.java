package org.levimc.lip.catalog;

import com.google.gson.Gson;
import com.google.gson.JsonElement;

import org.levimc.lip.engine.Cancel;
import org.levimc.lip.engine.PackageEngine;
import org.levimc.lip.engine.Source;
import org.levimc.lip.engine.TextFormats;
import org.levimc.lip.ids.PackageId;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

import java.io.File;
import java.io.IOException;
import java.io.Reader;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.time.Instant;
import java.time.LocalDate;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.time.format.DateTimeParseException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.Executor;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import okhttp3.HttpUrl;
import okhttp3.ResponseBody;

/**
 * The catalogue of levimc.org (lip-catalog(7)) as a launcher reads it: its mods that have a client entry for the
 * platform of the instances ({@link CatalogEnv#platform()}), kept in memory and in a copy on disk, with the search and
 * filters of its window ({@link Search}). A program builds one over its {@link CatalogEnv}, or sets the default one
 * with {@link #init} and reads it with {@link #get}.
 */
public final class Catalog {
    /**
     * How long a fetched catalogue is used without the network (lip's and LeviLauncher's: ten minutes, the API's
     * max-age). After that every document is revalidated (Cache-Control: max-age=0 through the HTTP cache, so an
     * unchanged one is a 304 to If-None-Match / If-Modified-Since), and the copy on disk serves when that fails.
     */
    public static final long MAX_AGE_MS = TimeUnit.MINUTES.toMillis(10);
    private static final long FUTURE_SKEW_MS = TimeUnit.MINUTES.toMillis(1);
    static final Gson GSON = new Gson();
    /** Text order of names and labels: case-insensitive, then upper case first. */
    static final Comparator<String> TEXT_ORDER = String.CASE_INSENSITIVE_ORDER.thenComparing(Comparator.reverseOrder());

    public static final class Result {
        final Catalog.Index index;
        public Catalog.Index index() {
            return index;
        }
        final long fetchedAtMs;
        public long fetchedAtMs() {
            return fetchedAtMs;
        }
        final boolean stale;
        public boolean stale() {
            return stale;
        }
        final CatalogException error;
        public CatalogException error() {
            return error;
        }

        Result(Catalog.Index index, long fetchedAtMs, boolean stale, CatalogException error) {
            this.index = index;
            this.fetchedAtMs = fetchedAtMs;
            this.stale = stale;
            this.error = error;
        }
    }

    /** The catalogue copy on disk ({@link #CACHE_FILE}): the details without their READMEs, and when they were fetched. */
    public static final class Cache {
        public static final class Doc {
            String fetchedAt;
            public String fetchedAt() {
                return fetchedAt;
            }
            List<CatalogModels.Detail> details;
            public List<CatalogModels.Detail> details() {
                return details;
            }

            long fetchedAtMs() throws IOException {
                try {
                    return fetchedAt == null ? 0 : OffsetDateTime.parse(fetchedAt).toInstant().toEpochMilli();
                } catch (DateTimeParseException e) {
                    throw new IOException("invalid time " + fetchedAt, e);
                }
            }
        }

        private final File path;

        public Cache(File path) {
            this.path = path;
        }

        public File path() {
            return path;
        }

        public Doc load() throws IOException {
            try (Reader r = Files.newBufferedReader(path.toPath(), StandardCharsets.UTF_8)) {
                Doc d = GSON.fromJson(r, Doc.class);
                if (d == null) throw new IOException("empty catalogue cache");
                List<CatalogModels.Detail> details = new ArrayList<>();
                for (CatalogModels.Detail x : CatalogModels.Detail.list(d.details)) if (x != null && !CatalogStrings.trim(x.id).isEmpty()) details.add(x);
                d.details = details;
                return d;
            } catch (RuntimeException e) {
                throw new IOException("invalid catalogue cache: " + e.getMessage(), e);
            }
        }

        public void save(List<CatalogModels.Detail> details, long atMs) throws IOException {
            Doc d = new Doc();
            d.fetchedAt = Instant.ofEpochMilli(atMs).toString();
            d.details = details;
            TextFormats.writeAtomically(path, GSON.toJson(d).getBytes(StandardCharsets.UTF_8));
        }
    }

    private static volatile Catalog instance;

    private final CatalogEnv env;
    private final Catalog.Client client;
    /** The copy on disk; null without a data directory. */
    private final Cache cache;
    private final LoaderDbClient loaderDb;
    private final ClientVersions clientVersions;

    private final Object lock = new Object();
    private Result memory;
    private CompletableFuture<Result> inflight;
    private boolean inflightRefresh;
    /** When the last fetch failed. */
    private long failedAt;
    /** Package documents fetched one by one (package pages, README); the most recent few. */
    private final Map<String, CatalogModels.Detail> direct = new LinkedHashMap<String, CatalogModels.Detail>(16, 0.75f, true) {
        @Override
        protected boolean removeEldestEntry(Map.Entry<String, CatalogModels.Detail> eldest) {
            return size() > 20;
        }
    };
    /** The disk copy as an index, read once for {@link #offlineIndex}. */
    private volatile Catalog.Index diskIndex;

    /**
     * The name of the copy on disk in {@link CatalogEnv#dataDir()}: of files of version 5 of the API, so that a copy
     * that an earlier SDK wrote of another version is never read.
     */
    public static final String CACHE_FILE = "catalog.v5.json";

    /** A catalogue over env, with its copy on disk in its data directory, and the files from levimc.org. */
    public Catalog(CatalogEnv env) {
        this(env, Client.DEFAULT_BASE_URL);
    }

    /**
     * A catalogue over env whose files are below baseUrl (tests), with the versions of the client from levimc.org
     * ({@link ClientVersions#DEFAULT_BASE_URL}).
     */
    public Catalog(CatalogEnv env, String baseUrl) {
        this(env, baseUrl, ClientVersions.DEFAULT_BASE_URL);
    }

    /**
     * A catalogue over env whose files are below baseUrl, and whose files of the versions of the client are below
     * mcBaseUrl (tests); null or blank means levimc.org's.
     */
    public Catalog(CatalogEnv env, String baseUrl, String mcBaseUrl) {
        if (env == null) throw new IllegalArgumentException("no environment");
        this.env = env;
        this.client = new Client(env, baseUrl);
        this.cache = env.dataDir() == null ? null : new Cache(new File(env.dataDir(), CACHE_FILE));
        this.loaderDb = new LoaderDbClient(env, client.baseUrl);
        this.clientVersions = new ClientVersions(env, mcBaseUrl);
    }

    /** Makes a catalogue over env the default one ({@link #get}), replacing any; returns it. */
    public static Catalog init(CatalogEnv env) {
        Catalog c = new Catalog(env);
        instance = c;
        return c;
    }

    /** Sets the default catalogue (null: none). */
    public static void setDefault(Catalog catalog) {
        instance = catalog;
    }

    /** The default catalogue; IllegalStateException before {@link #init}. */
    public static Catalog get() {
        Catalog s = instance;
        if (s == null) throw new IllegalStateException("Catalog.init has not run");
        return s;
    }

    public CatalogEnv env() {
        return env;
    }

    /** The loader list, read from the file of LeviLamina of this catalogue with the same environment. */
    public LoaderDbClient loaderDb() {
        return loaderDb;
    }

    /** The versions of the client of levimc.org, read with the same environment. */
    public ClientVersions clientVersions() {
        return clientVersions;
    }

    public Result cached() {
        synchronized (lock) {
            return memory;
        }
    }

    /** When the catalogue was last fetched; 0 when never (the copy is written right after each fetch). */
    public long lastFetchedAtMs() {
        Result m = cached();
        if (m != null) {
            return m.fetchedAtMs;
        }
        return cache == null ? 0 : cache.path().lastModified();
    }

    /** The catalogue without the network: the one in memory, else the disk copy whatever its age; null when none. */
    public Catalog.Index offlineIndex() {
        Result m = cached();
        if (m != null) {
            return m.index;
        }
        Catalog.Index idx = diskIndex;
        if (idx == null && cache != null && cache.path().isFile()) {
            try {
                diskIndex = idx = Catalog.Index.build(cache.load().details, env.platform());
            } catch (IOException e) {
                env.warn("cannot read the catalogue copy: " + e.getMessage(), e);
            }
        }
        return idx;
    }

    private static boolean fresh(long atMs) {
        return fresh(atMs, System.currentTimeMillis());
    }

    /** Whether a catalogue fetched at {@code atMs} is fresh at {@code now} (a time in the future is not, beyond a skew). */
    static boolean fresh(long atMs, long now) {
        return now - atMs < MAX_AGE_MS && atMs < now + FUTURE_SKEW_MS;
    }

    public Result load(boolean refresh, Cancel c) throws CatalogException {
        CatalogStrings.check(c);
        CompletableFuture<Result> f;
        boolean start = false;
        synchronized (lock) {
            // A stale result is kept for a while after a failed fetch instead of fetching again at once.
            if (!refresh && memory != null && (memory.stale ? System.currentTimeMillis() - failedAt < LoaderDbClient.RETRY_AFTER_MS
                    : fresh(memory.fetchedAtMs))) {
                return memory;
            }
            if (inflight != null && (inflightRefresh || !refresh)) {
                f = inflight;
            } else {
                f = new CompletableFuture<>();
                inflight = f;
                inflightRefresh = refresh;
                start = true;
            }
        }
        if (start) {
            CompletableFuture<Result> mine = f;
            try {
                env.executor().execute(() -> runLoad(mine, refresh));
            } catch (RuntimeException e) {
                runLoad(mine, refresh, e);
            }
        }
        return await(c, f);
    }

    private void runLoad(CompletableFuture<Result> f, boolean refresh) {
        runLoad(f, refresh, null);
    }

    /** Loads into f; with rejected (the executor refused the load), fails as it. */
    private void runLoad(CompletableFuture<Result> f, boolean refresh, RuntimeException rejected) {
        try {
            if (rejected != null) throw unavailable("cannot start loading: " + rejected, rejected);
            Result r = loadUncached(refresh);
            synchronized (lock) {
                memory = r;
                if (r.stale) failedAt = System.currentTimeMillis();
                if (inflight == f) {
                    inflight = null;
                }
            }
            f.complete(r);
        } catch (Throwable t) {
            Result fallback;
            synchronized (lock) {
                fallback = memory;
                failedAt = System.currentTimeMillis();
                if (inflight == f) {
                    inflight = null;
                }
            }
            if (fallback != null && t instanceof CatalogException) {
                // The window keeps showing the older catalogue when a refresh fails.
                Result stale = new Result(fallback.index, fallback.fetchedAtMs, true, (CatalogException) t);
                synchronized (lock) {
                    memory = stale;
                }
                f.complete(stale);
            } else {
                f.completeExceptionally(t);
            }
        }
    }

    private static Result await(Cancel c, CompletableFuture<Result> f) throws CatalogException {
        while (true) {
            try {
                return f.get(100, TimeUnit.MILLISECONDS);
            } catch (TimeoutException e) {
                CatalogStrings.check(c);
            } catch (InterruptedException e) {
                Thread.currentThread().interrupt();
                throw CatalogException.cancelled();
            } catch (ExecutionException e) {
                Throwable cause = e.getCause();
                if (cause instanceof CatalogException) throw (CatalogException) cause;
                throw unavailable(String.valueOf(cause), cause);
            }
        }
    }

    private Result loadUncached(boolean refresh) throws CatalogException {
        List<CatalogModels.Detail> cachedDetails = Collections.emptyList();
        long fetchedAt = 0;
        try {
            if (cache == null) throw new IOException("no copy on disk");
            Cache.Doc doc = cache.load();
            cachedDetails = doc.details;
            fetchedAt = doc.fetchedAtMs();
            if (!refresh && fresh(fetchedAt)) {
                return new Result(Catalog.Index.build(cachedDetails, env.platform()), fetchedAt, false, null);
            }
        } catch (IOException ignored) {
            // no usable copy
        }
        Map<String, CatalogModels.Detail> prev = new HashMap<>();
        for (CatalogModels.Detail d : cachedDetails) {
            prev.put(d.id, d);
        }
        List<CatalogModels.Detail> details;
        try {
            details = client.fetchDetails(prev, null);
        } catch (CatalogException e) {
            if (!cachedDetails.isEmpty()) {
                return new Result(Catalog.Index.build(cachedDetails, env.platform()), fetchedAt, true, e);
            }
            throw e;
        }
        long at = System.currentTimeMillis();
        if (cache != null) {
            try {
                cache.save(details, at);
            } catch (IOException e) {
                // the catalogue still loaded; the next start fetches again
                env.warn("cannot write the catalogue copy: " + e.getMessage(), e);
            }
        }
        return new Result(Catalog.Index.build(details, env.platform()), at, false, null);
    }

    public CatalogModels.Detail fetchDetail(String identifier, boolean refresh, Cancel ctx) throws CatalogException {
        String key = Catalog.Index.lookupKey(identifier);
        if (!refresh) {
            synchronized (lock) {
                CatalogModels.Detail d = direct.get(key);
                if (d != null) {
                    return d;
                }
            }
        }
        // "owner/repo" (as typed or linked) names "github.com/owner/repo".
        Catalog.Index.Reference ref = Catalog.Index.parseReference(identifier);
        CatalogModels.Detail d = client.fetchDetail(ref != null ? ref.id : identifier, ctx);
        synchronized (lock) {
            direct.put(key, d);
        }
        return d;
    }

    public CatalogModels.Package findPackage(String identifier, Cancel ctx) throws CatalogException {
        Result r;
        CatalogException loadError = null;
        try {
            r = load(false, ctx);
        } catch (CatalogException e) {
            if (e.code().equals(CatalogException.ERR_PKG_TASK_CANCELLED)) throw e;
            r = null;
            loadError = e;
        }
        if (r != null) {
            CatalogModels.Package p = r.index.find(identifier);
            if (p != null) {
                return p;
            }
        }
        CatalogModels.Detail d;
        try {
            d = fetchDetail(identifier, false, ctx);
        } catch (CatalogException e) {
            if (loadError != null && !e.code().equals(CatalogException.ERR_PKG_NOT_FOUND)) {
                throw loadError;
            }
            throw e;
        }
        CatalogModels.Package p = Catalog.Index.parsePackage(d, env.platform());
        if (p == null) {
            throw notFound(CatalogStrings.trim(identifier) + " has no variant for client on " + env.platform());
        }
        if (r != null) {
            r.index.add(p);
        }
        return p;
    }

    /** The READMEs of a package as its file of the catalogue has them (those without text left out). */
    public List<CatalogModels.ReadmeEntry> readmes(String identifier, Cancel ctx) throws CatalogException {
        CatalogModels.Detail d = fetchDetail(identifier, false, ctx);
        List<CatalogModels.ReadmeEntry> out = new ArrayList<>();
        for (CatalogModels.Detail.Readme r : CatalogModels.Detail.list(d.readmes)) {
            if (r != null && !CatalogStrings.trim(r.text).isEmpty()) out.add(new CatalogModels.ReadmeEntry(r.file, r.lang, r.text));
        }
        return out;
    }

    /**
     * The README of a package to show in an interface whose language is language ("en", "zh-Hans" or "zh-Hant"):
     * {@link CatalogModels.ReadmeEntry#pick} of {@link #readmes}; null when it has none.
     */
    public CatalogModels.ReadmeEntry readme(String identifier, String language, Cancel ctx) throws CatalogException {
        return CatalogModels.ReadmeEntry.pick(readmes(identifier, ctx), language);
    }

    /** The side of the server, and that of the client, of {@link #gameVersions}. */
    public static final String SIDE_SERVER = "server", SIDE_CLIENT = "client";

    /**
     * The builds of the game of side for platform, each with its game versions ({@link Versions#parseGame}), in the
     * order of its list (lip-sdk(3), "Game versions"):
     * <ul>
     * <li>{@link #SIDE_SERVER}: the strings of the array {@code server/<platform>} of the builds list,
     * {@code https://levimc.org/api/v5/mc/bds/versions/index.json} ({@code win-x64}, {@code linux-x64}), with the build
     * hint "windows" or "linux";</li>
     * <li>{@link #SIDE_CLIENT}: the versions of the client of platform ({@link ClientVersions}), each game once, its
     * previews named so.</li>
     * </ul>
     * What is not a build is left out. None, without a request, for another side or a platform without a list. The
     * file is read through the HTTP cache as the files of the catalogue are.
     *
     * @throws CatalogException {@code ERR_PKG_INDEX_UNAVAILABLE} when neither the site nor the cache has the list;
     *                          {@code ERR_PKG_TASK_CANCELLED} when cancel fires
     */
    public List<GameVersion> gameVersions(String side, String platform, Cancel cancel) throws CatalogException {
        String url = gameVersionsUrl(clientVersions.baseUrl(), side, platform);
        if (url == null) return Collections.emptyList();
        return readGameVersions(side, platform, env.readFile(cancel, url, false, CatalogException.ERR_PKG_INDEX_UNAVAILABLE));
    }

    /** The URL of the list of builds of side for platform below baseUrl; null when there is none. */
    static String gameVersionsUrl(String baseUrl, String side, String platform) {
        String base = baseUrl == null || baseUrl.trim().isEmpty() ? ClientVersions.DEFAULT_BASE_URL : baseUrl.trim();
        if (SIDE_SERVER.equals(side)) {
            return serverMember(platform) == null ? null : base.replaceAll("/+$", "") + "/bds/versions/index.json";
        }
        return SIDE_CLIENT.equals(side) ? ClientVersions.url(base, platform) : null;
    }

    /** The member of the builds list that holds the builds of the server of platform; null when none does. */
    private static String serverMember(String platform) {
        if (platform != null && CatalogStrings.asciiEqualsIgnoreCase(platform, "win-x64")) return "server/win-x64";
        if (platform != null && CatalogStrings.asciiEqualsIgnoreCase(platform, "linux-x64")) return "server/linux-x64";
        return null;
    }

    /** {@link #gameVersions} of the list json; none when it is not a JSON object. */
    static List<GameVersion> readGameVersions(String side, String platform, String json) {
        List<GameVersion> out = new ArrayList<>();
        JsonElement doc;
        try {
            doc = com.google.gson.JsonParser.parseString(json == null ? "" : json);
        } catch (RuntimeException e) {
            return out;
        }
        if (doc == null || !doc.isJsonObject()) return out;
        if (SIDE_SERVER.equals(side)) {
            String member = serverMember(platform);
            JsonElement list = member == null ? null : doc.getAsJsonObject().get(member);
            if (list == null || !list.isJsonArray()) return out;
            String hint = member.endsWith("linux-x64") ? "linux" : "windows";
            for (JsonElement e : list.getAsJsonArray()) {
                if (e == null || !e.isJsonPrimitive() || !e.getAsJsonPrimitive().isString()) continue;
                GameVersion g = Versions.parseGame(e.getAsString());
                if (g != null) out.add(g.withBuildHint(hint));
            }
        } else if (SIDE_CLIENT.equals(side)) {
            // The versions of the client, as ClientVersions reads them: each game once.
            for (ClientVersions.Version v : ClientVersions.read(platform, doc)) {
                GameVersion g = Versions.parseGame(v.version, v.preview);
                if (g != null) out.add(g);
            }
        }
        return out;
    }

    /** Where the versions of a package come from when it is resolved ({@link #versionSource}). */
    public enum VersionSource {
        /** The git version tags of its repository: every package other than the game, LiteLDev's included. */
        GIT,
        /** The versions of the game ({@link #gameVersions}): github.com/LiteLDev/minecraft and github.com/LiteLDev/bds. */
        GAME
    }

    /** Where the versions of the package id (without a variant) come from when it is resolved. */
    public static VersionSource versionSource(String id) {
        return PackageId.isGame(id) ? VersionSource.GAME : VersionSource.GIT;
    }

    /**
     * The versions that the catalogue lists for a package: the "version" of each member of "versions" of its file of
     * the catalogue, {@code https://levimc.org/api/v5/mods/<id>/index.json}, in its order. A read for user interfaces
     * only: what an engine resolves a package to comes from its source ({@link #versionSource}), never from this list.
     *
     * @throws CatalogException {@code ERR_PKG_NOT_FOUND} when the catalogue has no file for it;
     *                          {@code ERR_PKG_INDEX_UNAVAILABLE} when the file cannot be read;
     *                          {@code ERR_PKG_TASK_CANCELLED} when ctx fires
     */
    public List<String> versionList(String id, Cancel ctx) throws CatalogException {
        CatalogModels.Detail d = fetchDetail(id, false, ctx);
        List<String> out = new ArrayList<>();
        for (CatalogModels.Detail.Version v : CatalogModels.Detail.list(d.versions)) {
            if (v != null && v.version != null) out.add(v.version);
        }
        return out;
    }

    public final static class Index {
        private final List<CatalogModels.Package> packages = new ArrayList<>();
        private final Map<String, CatalogModels.Package> byId = new HashMap<>();

        private Index() {
        }

        public synchronized List<CatalogModels.Package> packages() {
            return Collections.unmodifiableList(new ArrayList<>(packages));
        }

        public synchronized int size() {
            return packages.size();
        }

        // ---- identifiers -------------------------------------------------------

        private static String withoutScheme(String s) {
            return s.replaceFirst("(?i)^https?://", "");
        }

        private static String before(String s, char c) {
            int i = s.indexOf(c);
            return i < 0 ? s : s.substring(0, i);
        }

        private static List<String> segments(String path) {
            List<String> out = new ArrayList<>();
            for (String p : path.split("/")) if (!p.isEmpty()) out.add(p);
            return out;
        }

        /**
         * The lower-case "host/owner/repo" an identifier names ("owner/repo" is on github.com, a bare name such as
         * "levilamina" is github.com/liteldev/levilamina, as in the deps of a lip.toml); no variant or version.
         */
        public static String lookupKey(String v) {
            List<String> parts = segments(before(before(withoutScheme(CatalogStrings.key(v)), '@'), '#'));
            if (parts.size() == 2 && !parts.get(0).contains(".")) {
                return "github.com/" + String.join("/", parts);
            }
            if (parts.size() == 1 && !parts.get(0).contains(".") && !parts.get(0).startsWith("@")) {
                return CatalogStrings.key(Source.BARE_PREFIX) + parts.get(0);
            }
            return String.join("/", parts);
        }

        public static final class Reference {
            final String id;
            public String id() {
                return id;
            }
            final String variant;
            public String variant() {
                return variant;
            }
            final String version;
            public String version() {
                return version;
            }

            Reference(String id, String variant, String version) {
                this.id = id;
                this.variant = variant;
                this.version = version;
            }
        }

        /** "[https://][host/]owner/repo[#variant][@version]"; null when s names no package. */
        public static Reference parseReference(String s) {
            s = CatalogStrings.trim(s);
            String version = "";
            String variant = "";
            int at = s.lastIndexOf('@');
            if (at >= 0) {
                version = s.substring(at + 1).trim();
                s = s.substring(0, at).trim();
            }
            int hash = s.indexOf('#');
            if (hash >= 0) {
                variant = s.substring(hash + 1).trim();
                s = s.substring(0, hash).trim();
            }
            List<String> parts = segments(withoutScheme(s));
            String id;
            if (parts.size() == 2 && !parts.get(0).contains(".")) {
                id = "github.com/" + parts.get(0) + "/" + parts.get(1);
            } else if (parts.size() == 3 && parts.get(0).contains(".")) {
                id = String.join("/", parts);
            } else {
                return null;
            }
            return id.matches(".*[ \\\\:*?\"<>|].*") ? null : new Reference(id, variant, version);
        }

        public static String detailUrl(String base, String identifier) {
            HttpUrl b = HttpUrl.parse(base == null ? "" : base);
            List<String> parts = segments(withoutScheme(before(CatalogStrings.trim(identifier), '#')));
            if (b == null || parts.isEmpty()) {
                return "";
            }
            HttpUrl.Builder u = b.newBuilder();
            for (String seg : parts) u.addPathSegment(seg);
            return u.addPathSegment("index.json").build().toString();
        }

        /** raw as an absolute http(s) URL; "" when it is not one. */
        static String normalizeHttpUrl(String raw) {
            HttpUrl u = HttpUrl.parse(CatalogStrings.trim(raw));
            return u == null ? "" : u.toString();
        }

        static String inferAuthor(String identifier) {
            List<String> parts = segments(identifier);
            if (parts.size() >= 3 && parts.get(0).contains(".")) {
                return parts.get(1);
            }
            if (parts.size() >= 2) {
                return parts.get(parts.size() - 2);
            }
            return "";
        }

        static String inferProjectUrl(String identifier) {
            String direct = normalizeHttpUrl(identifier);
            if (!direct.isEmpty()) {
                return direct;
            }
            List<String> parts = segments(CatalogStrings.trim(identifier));
            if (parts.size() < 2) {
                return "";
            }
            if (parts.size() == 2 && !parts.get(0).contains(".") && !parts.get(0).contains(":")) {
                return normalizeHttpUrl("https://github.com/" + parts.get(0) + "/" + parts.get(1));
            }
            return normalizeHttpUrl("https://" + String.join("/", parts));
        }

        // ---- parsing -----------------------------------------------------------

        /** Variant names as rule A2 prefers them: "client", the default "", then the others by name (exact). */
        static int compareVariantNames(String a, String b) {
            int d = variantRank(a) - variantRank(b);
            return d != 0 ? d : a.compareTo(b);
        }

        private static int variantRank(String k) {
            return k.equals("client") ? 0 : k.isEmpty() ? 1 : 2;
        }

        /** Whether an entry is of the side "client", compared exactly (lip-catalog(7), "Compatibility of the client"). */
        private static boolean isClient(CatalogModels.Detail.Entry e) {
            return e != null && PackageEngine.SIDE.equals(e.side);
        }

        /**
         * Whether a launcher installs an entry of platform into an instance of rid: the platforms are equal, compared
         * ASCII case-insensitively ("" never).
         */
        static boolean selects(String platform, String rid) {
            return platform != null && !platform.isEmpty() && CatalogStrings.asciiEqualsIgnoreCase(platform, rid);
        }

        /**
         * The variant to install (the site's preferredVariant, rule A2): in the newest version (by version
         * number) where a variant has a client entry for platform, the best such variant; null when none has.
         */
        static String preferredVariant(CatalogModels.Detail d, String platform) {
            List<CatalogModels.Detail.Version> versions = new ArrayList<>();
            for (CatalogModels.Detail.Version v : CatalogModels.Detail.list(d.versions)) {
                if (v != null && !CatalogStrings.trim(v.version).isEmpty() && v.variants != null) versions.add(v);
            }
            versions.sort((x, y) -> -CatalogModels.Versions.compare(CatalogStrings.trim(x.version), CatalogStrings.trim(y.version)));
            for (CatalogModels.Detail.Version v : versions) {
                String best = null;
                for (Map.Entry<String, List<CatalogModels.Detail.Entry>> e : v.variants.entrySet()) {
                    for (CatalogModels.Detail.Entry x : CatalogModels.Detail.list(e.getValue())) {
                        if (isClient(x) && selects(x.platform, platform)) {
                            if (best == null || compareVariantNames(e.getKey(), best) < 0) best = e.getKey();
                            break;
                        }
                    }
                }
                if (best != null) return best;
            }
            return null;
        }

        private static String variantPackageIdentifier(String identifier, String key) {
            String base = before(CatalogStrings.trim(identifier), '#').trim();
            // The default variant "" is the bare id ("id#" is not a valid source).
            return base.isEmpty() || key.trim().isEmpty() ? base : base + "#" + key.trim();
        }

        /** Entries' dependencies merged (each in key order, blank keys and ranges dropped; the first entry naming a key wins). */
        private static Map<String, String> mergedDeps(List<CatalogModels.Detail.Entry> entries) {
            Map<String, String> out = new LinkedHashMap<>();
            for (CatalogModels.Detail.Entry e : entries) {
                for (Map.Entry<String, String> x : new TreeMap<>(e.deps == null ? Collections.<String, String>emptyMap() : e.deps).entrySet()) {
                    String nk = CatalogStrings.trim(x.getKey()), rng = CatalogStrings.trim(x.getValue());
                    // A fake dependency stays, for PackageFile to see whether the version is a modpack.
                    if (!nk.isEmpty() && !rng.isEmpty()) out.putIfAbsent(nk, rng);
                }
            }
            return out;
        }

        /**
         * The variants with a client entry for platform in some version, the preferred one first, then in rule
         * A2's order. A variant's files are its versions with client entries of any platform (newest first; one
         * for another platform only is unavailable); a file depends on what its entries for platform depend on
         * (as lip derives it). A file without one depends on nothing: what other platforms' entries need (such as
         * LeviLamina for Windows) says nothing about this one, which only shows as unavailable.
         */
        static List<CatalogModels.Variant> variantsOf(CatalogModels.Detail d, String identifier, String platform) {
            Map<String, Map<String, List<CatalogModels.Detail.Entry>>> byName = new LinkedHashMap<>();
            Set<String> qualifying = new HashSet<>();
            Map<String, List<String>> gamesOf = new HashMap<>();
            Set<String> lipVersions = new HashSet<>();
            Map<String, List<CatalogModels.Detail.Entry>> clientsOf = new HashMap<>();
            for (CatalogModels.Detail.Version ver : CatalogModels.Detail.list(d.versions)) {
                String version = ver == null ? "" : CatalogStrings.trim(ver.version);
                if (version.isEmpty() || ver.variants == null) continue;
                if (ver.format != null && ver.format >= 4) lipVersions.add(version);
                List<String> games = CatalogModels.Detail.Games.client(ver.games);
                if (games != null) gamesOf.putIfAbsent(version, games);
                for (Map.Entry<String, List<CatalogModels.Detail.Entry>> va : ver.variants.entrySet()) {
                    for (CatalogModels.Detail.Entry e : CatalogModels.Detail.list(va.getValue())) {
                        if (!isClient(e)) continue;
                        clientsOf.computeIfAbsent(version, k -> new ArrayList<>()).add(e);
                        byName.computeIfAbsent(va.getKey(), k -> new LinkedHashMap<>())
                                .computeIfAbsent(version, k -> new ArrayList<>()).add(e);
                        if (selects(e.platform, platform)) qualifying.add(va.getKey());
                    }
                }
            }
            String preferred = preferredVariant(d, platform);
            List<CatalogModels.Variant> out = new ArrayList<>();
            for (Map.Entry<String, Map<String, List<CatalogModels.Detail.Entry>>> v : byName.entrySet()) {
                if (!qualifying.contains(v.getKey())) continue;
                List<CatalogModels.PackageFile> files = new ArrayList<>();
                for (Map.Entry<String, List<CatalogModels.Detail.Entry>> f : v.getValue().entrySet()) {
                    List<String> platforms = new ArrayList<>();
                    List<CatalogModels.Detail.Entry> mine = new ArrayList<>();
                    for (CatalogModels.Detail.Entry e : f.getValue()) {
                        platforms.add(e.platform == null ? "" : e.platform);
                        if (selects(e.platform, platform)) mine.add(e);
                    }
                    Map<String, String> deps = mergedDeps(mine);
                    List<String> games = gamesOf.get(f.getKey());
                    // games.client is shared by all client entries, even when their dependencies differ.
                    boolean platformSpecific = !mine.isEmpty() && (games != null || lipVersions.contains(f.getKey()))
                            && hasOtherClientDependencies(deps, clientsOf.get(f.getKey()));
                    files.add(new CatalogModels.PackageFile(f.getKey(), deps, platforms,
                            platformSpecific ? null : games, platformSpecific, lipVersions.contains(f.getKey())));
                }
                files.sort((x, y) -> -CatalogModels.Versions.compare(x.version, y.version));
                out.add(new CatalogModels.Variant(v.getKey(), variantPackageIdentifier(identifier, v.getKey()), files));
            }
            out.sort((x, y) -> x.key.equals(preferred) != y.key.equals(preferred) ? (x.key.equals(preferred) ? -1 : 1)
                    : compareVariantNames(x.key, y.key));
            return out;
        }

        private static boolean hasOtherClientDependencies(Map<String, String> deps, List<CatalogModels.Detail.Entry> entries) {
            Map<String, String> selected = new LinkedHashMap<>(deps);
            selected.keySet().removeIf(CatalogModels::isFakeDependency);
            for (CatalogModels.Detail.Entry entry : entries) {
                Map<String, String> other = mergedDeps(Collections.singletonList(entry));
                other.keySet().removeIf(CatalogModels::isFakeDependency);
                if (!other.isEmpty() && !selected.equals(other)) return true;
            }
            return false;
        }

        /**
         * The version the catalogue's deps describe (the site's depsOf): the one "latest" names, else the first one
         * listed (the newest); null when none is. Not the latest version of lip-catalog(7), "Versions and variants",
         * which {@link CatalogModels.Versions#pickTargetVersion} gives.
         */
        private static CatalogModels.Detail.Version latestVersion(CatalogModels.Detail d) {
            CatalogModels.Detail.Version latest = null;
            String want = d.latest == null ? "" : CatalogStrings.trim(d.latest.version);
            for (CatalogModels.Detail.Version v : CatalogModels.Detail.list(d.versions)) {
                String s = v == null ? "" : CatalogStrings.trim(v.version);
                if (s.isEmpty()) continue;
                if (latest == null) latest = v;
                if (!want.isEmpty() && s.equals(want)) {
                    return v;
                }
            }
            return latest;
        }

        /**
         * Whether the package declares {@code @library = "*"}: an entry of its latest version has it, or the id has it
         * implicitly ({@link org.levimc.lip.ids.Dependency#declaresLibrary}).
         */
        static boolean declaresLibrary(CatalogModels.Detail d, String id) {
            CatalogModels.Detail.Version latest = latestVersion(d);
            if (latest != null && latest.variants != null) {
                for (List<CatalogModels.Detail.Entry> entries : latest.variants.values()) {
                    for (CatalogModels.Detail.Entry e : CatalogModels.Detail.list(entries)) {
                        if (e != null && org.levimc.lip.ids.Dependency.declaresLibrary(null, e.deps)) return true;
                    }
                }
            }
            return org.levimc.lip.ids.Dependency.declaresLibrary(id, null);
        }

        /** The site's depsOf for the latest version: bare ids as the catalogue names them, the package left out. */
        static Map<String, String> latestDeps(CatalogModels.Detail d) {
            CatalogModels.Detail.Version latest = latestVersion(d);
            Map<String, String> canonical = new HashMap<>();
            if (d.dependencies != null) {
                for (Map.Entry<String, CatalogModels.Detail.Ref> e : d.dependencies.entrySet()) {
                    CatalogModels.Detail.Ref r = e.getValue();
                    if (r != null && !CatalogStrings.trim(r.id).isEmpty() && !CatalogStrings.trim(r.url).isEmpty()) {
                        canonical.put(CatalogStrings.key(e.getKey()), r.id.trim());
                    }
                }
            }
            Map<String, List<String>> ranges = new TreeMap<>();
            if (latest != null && latest.variants != null) {
                // The document's order: variant by variant, entry by entry, key by key.
                for (List<CatalogModels.Detail.Entry> entries : latest.variants.values()) {
                    for (CatalogModels.Detail.Entry e : CatalogModels.Detail.list(entries)) {
                        if (e == null || e.deps == null) continue;
                        for (Map.Entry<String, String> x : e.deps.entrySet()) {
                            // A key "<id>" without '/' names github.com/LiteLDev/<id> (lip-catalog(7), "Members").
                            String bare = Source.expandBare(before(x.getKey(), '#').trim());
                            if (bare.isEmpty() || CatalogModels.isFakeDependency(bare)) continue;
                            String target = canonical.getOrDefault(CatalogStrings.key(bare), bare);
                            if (target.equalsIgnoreCase(CatalogStrings.trim(d.id))) continue;
                            List<String> list = ranges.computeIfAbsent(target, k -> new ArrayList<>());
                            if (!list.contains(x.getValue())) list.add(x.getValue());
                        }
                    }
                }
            }
            Map<String, String> out = new LinkedHashMap<>();
            for (Map.Entry<String, List<String>> e : ranges.entrySet()) out.put(e.getKey(), String.join(" || ", e.getValue()));
            return out;
        }

        /** A detail as a package for side "client" on rid; null when no variant has a client entry for rid. */
        public static CatalogModels.Package parsePackage(CatalogModels.Detail d, String rid) {
            String id = d == null ? "" : CatalogStrings.trim(d.id);
            if (id.isEmpty()) {
                return null;
            }
            List<CatalogModels.Variant> variants = variantsOf(d, id, CatalogStrings.trim(rid));
            if (variants.isEmpty()) {
                return null;
            }
            String name = CatalogStrings.trim(d.name);
            String owner = CatalogStrings.trim(d.owner);
            // The index's (cut) description when the catalogue listed one: what the list shows and the search reads.
            String description = CatalogStrings.trim(d.catalogDescription != null ? d.catalogDescription : d.description);
            // Without a name, a mod is called by the last element of its id (lip-catalog(7), "Members").
            return new CatalogModels.Package(d, id, name.isEmpty() ? id.substring(id.lastIndexOf('/') + 1) : name, description,
                    owner.isEmpty() ? inferAuthor(id) : owner, CatalogFacets.licenseOf(id, d.license),
                    latestDeps(d), variants.get(0), variants);
        }

        /**
         * The packages of details, in their (the index's) order. A version that declares neither LeviLamina, nor the
         * client game, nor games of the catalogue, inherits the ranges of its dependencies ({@link #inheritRanges}).
         */
        public static Index build(List<CatalogModels.Detail> details, String rid) {
            Index idx = new Index();
            Popularity.fillMissing(CatalogModels.Detail.list(details));
            for (CatalogModels.Detail d : CatalogModels.Detail.list(details)) {
                CatalogModels.Package p = parsePackage(d, rid);
                if (p != null && !idx.byId.containsKey(p.identifier)) {
                    idx.byId.put(p.identifier, p);
                    idx.packages.add(p);
                }
            }
            idx.inheritRanges();
            return idx;
        }

        /** How deep {@link #inheritRanges} walks along dependencies. */
        static final int MAX_INHERIT_DEPTH = 8;

        /**
         * Gives each version that declares no dependency on LeviLamina or on the client game, and has no games of
         * the catalogue, the ranges of its dependencies, breadth first along the catalogue's packages, at most
         * {@link #MAX_INHERIT_DEPTH} deep (lip-catalog(7), "Compatibility of the client"): a mod that only depends on
         * another mod runs where that mod runs. Each dependency counts with the newest of its versions in the range;
         * one that declares ranges is not walked further.
         */
        private void inheritRanges() {
            List<CatalogModels.Package> before = new ArrayList<>(packages);
            for (int i = 0; i < before.size(); i++) {
                CatalogModels.Package p = before.get(i);
                boolean changed = false;
                List<CatalogModels.Variant> variants = new ArrayList<>();
                for (CatalogModels.Variant v : p.variants) {
                    boolean mine = false;
                    List<CatalogModels.PackageFile> files = new ArrayList<>();
                    for (CatalogModels.PackageFile f : v.files) {
                        if (f.inherits()) {
                            List<String> ll = new ArrayList<>(), game = new ArrayList<>();
                            dependencyRanges(p.identifier, f.otherDependencies, ll, game);
                            if (!ll.isEmpty() || !game.isEmpty()) {
                                f = f.inherit(ll, game);
                                mine = true;
                            }
                        }
                        files.add(f);
                    }
                    variants.add(mine ? new CatalogModels.Variant(v.key, v.packageIdentifier, files) : v);
                    changed |= mine;
                }
                if (!changed) continue;
                CatalogModels.Package q = p.withVariants(variants);
                packages.set(i, q);
                byId.put(q.identifier, q);
            }
        }

        /** Collects into ll and game the ranges of the first versions on each path along deps that declare any. */
        private void dependencyRanges(String self, Map<String, String> deps, List<String> ll, List<String> game) {
            final class Node {
                final String id, range;
                final int depth;

                Node(String id, String range, int depth) {
                    this.id = id;
                    this.range = range;
                    this.depth = depth;
                }
            }
            Set<String> seen = new HashSet<>();
            seen.add(CatalogStrings.key(self));
            java.util.ArrayDeque<Node> queue = new java.util.ArrayDeque<>();
            java.util.function.BiConsumer<Map<String, String>, Integer> push = (ds, depth) -> {
                for (Map.Entry<String, String> e : new TreeMap<>(ds).entrySet()) {
                    if (seen.add(CatalogStrings.key(e.getKey()))) queue.add(new Node(e.getKey(), e.getValue(), depth));
                }
            };
            push.accept(deps, 1);
            while (!queue.isEmpty()) {
                Node n = queue.poll();
                CatalogModels.Package dep = find(n.id);
                CatalogModels.Variant v = dep == null ? null : dep.defaultVariant();
                if (v == null) continue;
                CatalogModels.PackageFile file = null;
                for (CatalogModels.PackageFile f : v.files) { // the newest first
                    if (CatalogModels.Versions.compatible(f.version, Collections.singletonList(n.range))) {
                        file = f;
                        break;
                    }
                }
                if (file == null) continue;
                if (!file.llRanges.isEmpty() || !file.gameRanges.isEmpty()) {
                    for (String r : file.llRanges) if (!ll.contains(r)) ll.add(r);
                    for (String r : file.gameRanges) if (!game.contains(r)) game.add(r);
                    continue;
                }
                if (n.depth < MAX_INHERIT_DEPTH) push.accept(file.otherDependencies, n.depth + 1);
            }
        }

        public synchronized CatalogModels.Package find(String identifier) {
            String target = CatalogStrings.trim(identifier);
            if (target.isEmpty()) {
                return null;
            }
            CatalogModels.Package p = byId.get(target);
            if (p != null) {
                return p;
            }
            String base = before(target, '#');
            p = byId.get(base);
            if (p != null) {
                return p;
            }
            for (CatalogModels.Package q : packages) {
                if (q.identifier.equalsIgnoreCase(target) || q.identifier.equalsIgnoreCase(base)) {
                    return q;
                }
            }
            String key = lookupKey(target);
            if (key.isEmpty()) {
                return null;
            }
            for (CatalogModels.Package q : packages) {
                if (lookupKey(q.identifier).equals(key)) {
                    return q;
                }
            }
            return null;
        }

        public synchronized void add(CatalogModels.Package p) {
            if (p == null) {
                return;
            }
            CatalogModels.Package old = byId.put(p.identifier, p);
            if (old != null) {
                int i = packages.indexOf(old);
                if (i >= 0) {
                    packages.set(i, p);
                    return;
                }
            }
            packages.add(p);
        }
    }

    public final static class Client {
        public static final String DEFAULT_BASE_URL = "https://levimc.org/api/v5/mods/";
        public static final int WORKERS = 8;
        public static final long TIMEOUT_MS = 30_000;
        public static final long REQUEST_TIMEOUT_MS = 20_000;

        private final CatalogEnv env;
        final String baseUrl;
        private final Executor executor;

        public Client(CatalogEnv env) {
            this(env, DEFAULT_BASE_URL);
        }

        public Client(CatalogEnv env, String baseUrl) {
            if (env == null) throw new IllegalArgumentException("no environment");
            this.env = env;
            this.baseUrl = baseUrl == null || baseUrl.trim().isEmpty() ? DEFAULT_BASE_URL : baseUrl.trim();
            this.executor = env.executor();
        }

        public String detailUrl(String identifier) {
            return Catalog.Index.detailUrl(baseUrl, identifier);
        }

        private <T> T getJson(Cancel ctx, String url, Class<T> type) throws Exception {
            // max-age=0 revalidates a cached copy: an unchanged document is a 304.
            return env.get(url, "max-age=0", REQUEST_TIMEOUT_MS, resp -> {
                if (resp.code() == 404) {
                    throw notFound(url);
                }
                ResponseBody body = resp.body();
                if (resp.code() != 200 || body == null) {
                    throw new IOException("fetch " + url + ": status " + resp.code());
                }
                try {
                    return GSON.fromJson(body.charStream(), type);
                } catch (RuntimeException e) {
                    throw new IOException("decode " + url + ": " + e.getMessage(), e);
                }
            }, ctx);
        }

        /** The catalogue index (levimc.org/api/v5/mods/index.json): the listed mods, in relevance order. */
        static final class IndexDoc {
            /** JSON values as they come: a value of another type is skipped, as lip's index reader does. */
            static final class Mod {
                JsonElement id;
                JsonElement description;
                JsonElement side;
                JsonElement platform;
                JsonElement stars;
                JsonElement downloads;
                /** What the latest version installs: "modpack" alone, or any of "mod", "addon", "world" and "library". */
                JsonElement kinds;
            }

            List<Mod> mods;
        }

        /** A JSON string's value; null for anything else. */
        private static String str(JsonElement v) {
            return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isString() ? v.getAsString() : null;
        }

        /**
         * A count of the index (stars, downloads): a JSON number whose value is a non-negative integer, however it is
         * written ("3.0" and "1e2" are 3 and 100); 0, as if missing, for anything else: a negative number, a number
         * with a fraction, and a value that is not a number, a number given as text included (lip-catalog(7),
         * "Members").
         */
        static double count(JsonElement v) {
            if (v == null || !v.isJsonPrimitive() || !v.getAsJsonPrimitive().isNumber()) return 0;
            java.math.BigDecimal d;
            try {
                d = v.getAsJsonPrimitive().getAsBigDecimal();
            } catch (NumberFormatException e) {
                return 0;
            }
            if (d.signum() <= 0 || d.stripTrailingZeros().scale() > 0) return 0;
            return d.doubleValue();
        }

        /**
         * Every entry's popularity over the whole index (before the side and platform filter), by id as given
         * (lip-catalog(7), "Members" and "Popularity").
         */
        static Map<String, Popularity.Stat> popularity(IndexDoc doc) {
            List<Popularity.Entry> entries = new ArrayList<>();
            for (IndexDoc.Mod m : CatalogModels.Detail.list(doc == null ? null : doc.mods)) {
                String id = m == null ? null : str(m.id);
                if (id != null) entries.add(new Popularity.Entry(id, count(m.stars), count(m.downloads)));
            }
            return Popularity.compute(entries);
        }

        /** Whether a JSON list has want among its strings (trimmed, ignoring case). */
        private static boolean containsIgnoreCase(JsonElement values, String want) {
            if (values == null || !values.isJsonArray()) return false;
            for (JsonElement v : values.getAsJsonArray()) if (CatalogStrings.trim(str(v)).equalsIgnoreCase(want)) return true;
            return false;
        }

        /**
         * The packages of the index the launcher can install (their latest version runs on side "client" and on
         * platform, both ignoring case), each once (the first of ids equal ASCII case-insensitively), with the index's
         * description (null when it is not a string).
         */
        static Map<String, String> clientPackages(IndexDoc doc, String platform) {
            Map<String, String> out = new LinkedHashMap<>();
            Set<String> seen = new HashSet<>();
            for (IndexDoc.Mod m : CatalogModels.Detail.list(doc == null ? null : doc.mods)) {
                if (m == null) continue;
                String id = str(m.id);
                // A mod whose id is missing or empty, or that of a mod before it (ASCII case-insensitively), is left
                // out; ids are read as given, white space included (lip-catalog(7), "Members").
                if (id == null || id.isEmpty() || !seen.add(CatalogStrings.asciiLower(id))) continue;
                if (containsIgnoreCase(m.side, PackageEngine.SIDE) && containsIgnoreCase(m.platform, platform)) {
                    out.put(id, str(m.description));
                }
            }
            return out;
        }

        /**
         * The ids of the index that are modpacks: their {@code kinds} is an array that has the string "modpack"
         * (lip-catalog(7), "Members"); anything else is a mod.
         */
        static Set<String> modpacks(IndexDoc doc) {
            Set<String> out = new HashSet<>();
            for (IndexDoc.Mod m : CatalogModels.Detail.list(doc == null ? null : doc.mods)) {
                if (m == null || m.kinds == null || !m.kinds.isJsonArray()) continue;
                boolean modpack = false;
                for (JsonElement k : m.kinds.getAsJsonArray()) modpack |= CatalogModels.KIND_MODPACK.equals(str(k));
                String id = str(m.id);
                if (id != null && !id.isEmpty() && modpack) out.add(id);
            }
            return out;
        }

        public List<CatalogModels.Detail> fetchDetails(Map<String, CatalogModels.Detail> previous, Cancel parent) throws CatalogException {
            Cancel ctx2 = CatalogStrings.child(parent, TIMEOUT_MS);
            Map<String, String> descriptions;
            Map<String, Popularity.Stat> ranks;
            Set<String> modpacks;
            try {
                IndexDoc doc = getJson(ctx2, baseUrl.replaceAll("/+$", "") + "/index.json", IndexDoc.class);
                descriptions = clientPackages(doc, env.platform());
                ranks = popularity(doc);
                modpacks = modpacks(doc);
            } catch (Exception e) {
                // A missing index is an unavailable catalogue, not a missing package.
                throw wrap(parent, ctx2, e instanceof CatalogException ? new IOException(CatalogStrings.message(e), e) : e);
            }
            List<String> ids = new ArrayList<>(descriptions.keySet());
            int n = Math.min(WORKERS, ids.size());
            CatalogModels.Detail[] results = new CatalogModels.Detail[ids.size()];
            AtomicInteger next = new AtomicInteger();
            AtomicInteger fetched = new AtomicInteger();
            CountDownLatch done = new CountDownLatch(n);
            for (int w = 0; w < n; w++) {
                executor.execute(() -> {
                    try {
                        for (int i = next.getAndIncrement(); i < ids.size() && !ctx2.isCancelled(); i = next.getAndIncrement()) {
                            String id = ids.get(i);
                            CatalogModels.Detail d = null;
                            try {
                                d = fetchDetailRaw(ctx2, id);
                            } catch (Exception ignored) {
                                // skipped, or the previous copy is reused below
                            }
                            if (d != null) {
                                d.readmes = null; // a package page fetches its README itself
                                fetched.incrementAndGet();
                            } else if (previous != null) {
                                d = previous.get(id);
                            }
                            if (d != null) {
                                d.catalogDescription = descriptions.get(id);
                                Popularity.Stat rank = ranks.get(id);
                                d.catalogPercentile = rank == null ? null : rank.percentile;
                                d.catalogHeat = rank == null ? null : rank.heat;
                                d.catalogModpack = modpacks.contains(id);
                                results[i] = d;
                            }
                        }
                    } finally {
                        done.countDown();
                    }
                });
            }
            try {
                done.await();
            } catch (InterruptedException e) {
                ctx2.cancel();
                Thread.currentThread().interrupt();
            }
            if (ctx2.isCancelled()) {
                throw wrap(parent, ctx2, new IOException("cancelled"));
            }
            if (!ids.isEmpty() && fetched.get() == 0) {
                throw wrap(parent, ctx2, new IOException("failed to fetch the package details"));
            }
            List<CatalogModels.Detail> out = new ArrayList<>();
            for (CatalogModels.Detail d : results) {
                if (d != null) {
                    out.add(d);
                }
            }
            return out;
        }

        private static CatalogException wrap(Cancel parent, Cancel ctx2, Throwable err) {
            if (err instanceof CatalogException && ((CatalogException) err).code().equals(CatalogException.ERR_PKG_NOT_FOUND)) {
                return (CatalogException) err;
            }
            if (parent != null && parent.isCancelled()) {
                return CatalogException.cancelled();
            }
            if (ctx2.isCancelled()) {
                return new CatalogException(CatalogException.ERR_PKG_INDEX_TIMEOUT, "the mod catalogue did not respond in time", err);
            }
            return unavailable(CatalogStrings.message(err), err);
        }

        private CatalogModels.Detail fetchDetailRaw(Cancel ctx, String identifier) throws Exception {
            String u = detailUrl(identifier);
            if (u.isEmpty()) {
                throw notFound("");
            }
            CatalogModels.Detail d = getJson(ctx, u, CatalogModels.Detail.class);
            if (d == null) {
                throw notFound(u + " is empty");
            }
            if (CatalogStrings.trim(d.id).isEmpty()) {
                // The file of a mod without an id is that of the id of its URL (lip-catalog(7), "Members").
                d.id = CatalogStrings.trim(Index.before(CatalogStrings.trim(identifier), '#'));
                if (d.id.isEmpty()) throw notFound(u + " has no package id");
            }
            return d;
        }

        public CatalogModels.Detail fetchDetail(String identifier, Cancel parent) throws CatalogException {
            Cancel ctx2 = CatalogStrings.child(parent, REQUEST_TIMEOUT_MS);
            try {
                return fetchDetailRaw(ctx2, identifier);
            } catch (Exception e) {
                throw wrap(parent, ctx2, e);
            }
        }
    }

    public final static class Search {
        /** The search score with a search, else the index's order. */
        public static final String SORT_RELEVANCE = "relevance";
        /** By {@link Popularity}'s percentile. */
        public static final String SORT_POPULARITY = "popularity";
        public static final String SORT_UPDATED = "updated";
        /** By the catalogue's "created" (the first release). */
        public static final String SORT_NEWEST = "newest";
        /** The sorts, in the order the screen lists them. */
        public static final List<String> SORTS = Collections.unmodifiableList(
                Arrays.asList(SORT_RELEVANCE, SORT_POPULARITY, SORT_UPDATED, SORT_NEWEST));

        /** Categories (query key "category"): a mod, or a modpack (its latest version is one). */
        public static final String CATEGORY_MOD = "mod";
        public static final String CATEGORY_MODPACK = "modpack";
        /** The categories, in the order the screen lists them. */
        public static final List<String> CATEGORIES = Collections.unmodifiableList(Arrays.asList(CATEGORY_MOD, CATEGORY_MODPACK));

        private static final Set<String> HIDDEN = new HashSet<>(Arrays.asList("levilamina", "levilamina-loc", "crashlogger"));
        private static final Pattern LL_FILTER = Pattern.compile(
                "(\\d+\\.\\d+\\.\\d+(?:-[0-9A-Za-z-]+(?:\\.[0-9A-Za-z-]+)*)?)");

        private Search() {
        }

        /** Tag keys a filter includes, and those it excludes. */
        public static final class Facet {
            public static final Facet EMPTY = new Facet(null, null);

            final List<String> inc;
            public List<String> inc() {
                return inc;
            }
            final List<String> exc;
            public List<String> exc() {
                return exc;
            }

            public Facet(List<String> inc, List<String> exc) {
                this.inc = Collections.unmodifiableList(new ArrayList<>(inc == null ? Collections.emptyList() : inc));
                this.exc = Collections.unmodifiableList(new ArrayList<>(exc == null ? Collections.emptyList() : exc));
            }
        }

        /** The search, the filters (the site's catalog-query.ts, plus the LeviLamina version) and the sort. */
        public static final class Query {
            String text = "";
            public String text() {
                return text;
            }
            /** Sets {@link #text()}; this query. */
            public Query text(String text) {
                this.text = text;
                return this;
            }
            List<String> categories = new ArrayList<>();
            /** Categories ({@link #CATEGORIES}), any of them; none is all. */
            public List<String> categories() {
                return categories;
            }
            /** Sets {@link #categories()}; this query. */
            public Query categories(List<String> categories) {
                this.categories = categories;
                return this;
            }
            List<String> gv = new ArrayList<>();
            /** Catalogue game versions, any of them. */
            public List<String> gv() {
                return gv;
            }
            /** Sets {@link #gv()}; this query. */
            public Query gv(List<String> gv) {
                this.gv = gv;
                return this;
            }
            Facet tags = Facet.EMPTY;
            /** Tag keys ({@link CatalogFacets#tagKey}): every included one, none of the excluded. */
            public Facet tags() {
                return tags;
            }
            /** Sets {@link #tags()}; this query. */
            public Query tags(Facet tags) {
                this.tags = tags;
                return this;
            }
            List<String> licenses = new ArrayList<>();
            /** License families or SPDX ids, any of them. */
            public List<String> licenses() {
                return licenses;
            }
            /** Sets {@link #licenses()}; this query. */
            public Query licenses(List<String> licenses) {
                this.licenses = licenses;
                return this;
            }
            List<String> deps = new ArrayList<>();
            /** Bare ids every result depends on (any case). */
            public List<String> deps() {
                return deps;
            }
            /** Sets {@link #deps()}; this query. */
            public Query deps(List<String> deps) {
                this.deps = deps;
                return this;
            }
            List<String> authors = new ArrayList<>();
            /** Owners, any of them (any case). */
            public List<String> authors() {
                return authors;
            }
            /** Sets {@link #authors()}; this query. */
            public Query authors(List<String> authors) {
                this.authors = authors;
                return this;
            }
            String sort = SORT_RELEVANCE;
            public String sort() {
                return sort;
            }
            /** Sets {@link #sort()}; this query. */
            public Query sort(String sort) {
                this.sort = sort;
                return this;
            }
            String loaderVersion = "";
            /** A LeviLamina version results support ("" = any); off without {@link #db}. */
            public String loaderVersion() {
                return loaderVersion;
            }
            /** Sets {@link #loaderVersion()}; this query. */
            public Query loaderVersion(String loaderVersion) {
                this.loaderVersion = loaderVersion;
                return this;
            }
            LoaderDb db;
            public LoaderDb db() {
                return db;
            }
            /** Sets {@link #db()}; this query. */
            public Query db(LoaderDb db) {
                this.db = db;
                return this;
            }

            public Query copy() {
                Query q = new Query();
                q.text = text;
                q.categories = new ArrayList<>(categories);
                q.gv = new ArrayList<>(gv);
                q.tags = tags;
                q.licenses = new ArrayList<>(licenses);
                q.deps = new ArrayList<>(deps);
                q.authors = new ArrayList<>(authors);
                q.sort = sort;
                q.loaderVersion = loaderVersion;
                q.db = db;
                return q;
            }
        }

        /** How many filters are on (the search, sort and LeviLamina version do not count). */
        public static int filterCount(Query q) {
            return q.categories.size() + q.gv.size() + q.tags.inc.size() + q.tags.exc.size() + q.licenses.size() + q.deps.size() + q.authors.size();
        }

        /** q without the facet filters: the search, sort and LeviLamina version stay. */
        public static Query clearFilters(Query q) {
            Query out = q.copy();
            out.categories = new ArrayList<>();
            out.gv = new ArrayList<>();
            out.tags = Facet.EMPTY;
            out.licenses = new ArrayList<>();
            out.deps = new ArrayList<>();
            out.authors = new ArrayList<>();
            return out;
        }

        /** A tag through a chip's states: off, included, excluded, off. A hidden tag is ignored; an alias is its featured tag. */
        public static Facet cycleTag(Facet f, String tag) {
            String key = CatalogFacets.tagKey(tag);
            if (key == null) {
                return f;
            }
            List<String> inc = new ArrayList<>(f.inc);
            List<String> exc = new ArrayList<>(f.exc);
            if (inc.remove(key)) {
                exc.add(key);
            } else if (!exc.remove(key)) {
                inc.add(key);
            }
            return new Facet(inc, exc);
        }

        /** values with value added, or removed when present (ignoring case). */
        public static List<String> toggle(List<String> values, String value) {
            List<String> out = new ArrayList<>(values);
            if (!out.removeIf(v -> v.equalsIgnoreCase(value))) out.add(value);
            return out;
        }

        /** p's category: {@link #CATEGORY_MODPACK} for a modpack, else {@link #CATEGORY_MOD}. */
        public static String category(CatalogModels.Package p) {
            return p.modpack ? CATEGORY_MODPACK : CATEGORY_MOD;
        }

        public static boolean hidden(CatalogModels.Package p) {
            String name = CatalogStrings.key(p.name);
            String id = CatalogStrings.key(p.identifier);
            String last = id.substring(id.lastIndexOf('/') + 1);
            return HIDDEN.contains(name) || HIDDEN.contains(id) || HIDDEN.contains(last);
        }

        public static String normalizeLoaderFilter(String v) {
            String n = CatalogModels.Versions.normalizeSemverInput(v);
            Matcher m = LL_FILTER.matcher(n);
            if (m.find()) {
                return m.group(1);
            }
            return n;
        }

        // ---- text search (the site's search.ts) --------------------------------

        private static boolean wordChar(char c) {
            return Character.isLetterOrDigit(c);
        }

        /** 3 when token is a whole word of text, 2 the start of a word, 1 anywhere, 0 not at all. */
        static int matchQuality(String text, String token) {
            int best = 0;
            for (int at = text.indexOf(token); at >= 0 && best < 3; at = text.indexOf(token, at + 1)) {
                boolean start = at == 0 || !wordChar(text.charAt(at - 1));
                int end = at + token.length();
                boolean last = end >= text.length() || !wordChar(text.charAt(end));
                best = Math.max(best, start ? (last ? 3 : 2) : 1);
            }
            return best;
        }

        /** Name x3; repository path and owner x2; featured tag names in every language and visible tags x2; description x1. */
        private static String[] fields(CatalogModels.Package p) {
            Set<String> words = new LinkedHashSet<>();
            for (CatalogFacets.Featured f : CatalogFacets.featuredTagsOf(p.tags)) words.addAll(Arrays.asList(f.labels));
            words.addAll(CatalogFacets.visibleTags(p.tags));
            String id = p.identifier;
            String repo = id.contains("/") ? id.substring(id.indexOf('/') + 1).replace('/', ' ') : "";
            return new String[]{CatalogStrings.key(p.name), CatalogStrings.key(repo + " " + p.author),
                    CatalogStrings.key(String.join(" ", words)), CatalogStrings.key(p.description)};
        }

        private static final int[] WEIGHTS = {3, 2, 2, 1};

        /** The relevance of each package matching every word of text, by identifier; null without a search. */
        static Map<String, Integer> scores(List<CatalogModels.Package> pkgs, String text) {
            String q = CatalogStrings.key(text);
            if (q.isEmpty()) {
                return null;
            }
            Set<String> tokens = new LinkedHashSet<>(Arrays.asList(q.split("[\\p{IsWhite_Space},，、]+")));
            tokens.remove("");
            Map<String, Integer> out = new HashMap<>();
            for (CatalogModels.Package p : pkgs) {
                String[] f = fields(p);
                int total = 0;
                boolean all = true;
                for (String token : tokens) {
                    int score = 0;
                    for (int i = 0; i < f.length; i++) score += WEIGHTS[i] * matchQuality(f[i], token);
                    if (score == 0) {
                        all = false;
                        break;
                    }
                    total += score;
                }
                if (all) {
                    out.put(p.identifier, total + (f[0].equals(q) ? 100 : 0));
                }
            }
            return out;
        }

        // ---- filters (the site's catalog-query.ts) ------------------------------

        private static boolean anyEqualIgnoreCase(Collection<String> values, String v) {
            for (String x : values) if (x.equalsIgnoreCase(v)) return true;
            return false;
        }

        /** Whether p passes q's filters (the search apart). */
        static boolean matchesFilters(CatalogModels.Package p, Query q) {
            if (!q.categories.isEmpty() && !q.categories.contains(category(p))) {
                return false;
            }
            // A package that lists no game versions is not restricted to any.
            if (!q.gv.isEmpty() && !p.matchesGames(q.gv)) {
                return false;
            }
            List<String> keys = CatalogFacets.tagKeys(p.tags);
            if (!keys.containsAll(q.tags.inc) || !Collections.disjoint(keys, q.tags.exc)) {
                return false;
            }
            if (!q.licenses.isEmpty() && !q.licenses.contains(p.licenseFamily) && !anyEqualIgnoreCase(q.licenses, p.license)) {
                return false;
            }
            for (String d : q.deps) {
                if (!anyEqualIgnoreCase(p.deps.keySet(), d)) return false;
            }
            if (!q.authors.isEmpty() && !anyEqualIgnoreCase(q.authors, p.author)) {
                return false;
            }
            if (q.db != null && !q.db.isEmpty() && !CatalogStrings.trim(q.loaderVersion).isEmpty()) {
                return !p.llRanges.isEmpty() && CatalogModels.Versions.compatible(normalizeLoaderFilter(q.loaderVersion), p.llRanges);
            }
            return true;
        }

        /** What a query gives: the matches in order, what each filter offers, and how many results each option would give. */
        public static final class Result {
            final List<CatalogModels.Package> matched;
            public List<CatalogModels.Package> matched() {
                return matched;
            }
            final Options options;
            public Options options() {
                return options;
            }
            final Map<String, Integer> categoryCounts = new HashMap<>();
            /**
             * By option: an option of an OR group (category, game version, license, author) counted as the group's only
             * value, one of an AND group (tags, dependencies) as added to it (an excluded tag as included instead);
             * the other groups as they are. The options and the query's own values are counted.
             */
            public Map<String, Integer> categoryCounts() {
                return categoryCounts;
            }
            final Map<String, Integer> gvCounts = new HashMap<>();
            public Map<String, Integer> gvCounts() {
                return gvCounts;
            }
            final Map<String, Integer> tagCounts = new HashMap<>();
            public Map<String, Integer> tagCounts() {
                return tagCounts;
            }
            final Map<String, Integer> licenseCounts = new HashMap<>();
            public Map<String, Integer> licenseCounts() {
                return licenseCounts;
            }
            final Map<String, Integer> depCounts = new HashMap<>();
            public Map<String, Integer> depCounts() {
                return depCounts;
            }
            final Map<String, Integer> authorCounts = new HashMap<>();
            public Map<String, Integer> authorCounts() {
                return authorCounts;
            }

            Result(List<CatalogModels.Package> matched, Options options) {
                this.matched = Collections.unmodifiableList(matched);
                this.options = options;
            }
        }

        /** The visible packages matching q, sorted, with the filter options and counts. */
        public static Result run(List<CatalogModels.Package> pkgs, Query q) {
            List<CatalogModels.Package> listed = new ArrayList<>();
            for (CatalogModels.Package p : pkgs == null ? Collections.<CatalogModels.Package>emptyList() : pkgs) {
                if (!hidden(p)) listed.add(p);
            }
            Map<String, Integer> scores = scores(listed, q.text);
            List<CatalogModels.Package> base = new ArrayList<>();
            for (CatalogModels.Package p : listed) {
                if (scores == null || scores.containsKey(p.identifier)) base.add(p);
            }
            List<CatalogModels.Package> out = new ArrayList<>();
            for (CatalogModels.Package p : base) {
                if (matchesFilters(p, q)) out.add(p);
            }
            sortPackages(out, SORTS.contains(q.sort) ? q.sort : SORT_RELEVANCE, scores);
            Result r = new Result(out, options(listed));
            for (String c : withExtra(r.options.categories, q.categories)) {
                Query f = q.copy();
                f.categories = Collections.singletonList(c);
                r.categoryCounts.put(c, count(base, f));
            }
            for (String v : withExtra(r.options.gv, q.gv)) {
                Query f = q.copy();
                f.gv = Collections.singletonList(v);
                r.gvCounts.put(v, count(base, f));
            }
            List<String> stateTags = new ArrayList<>(q.tags.inc);
            stateTags.addAll(q.tags.exc);
            for (String key : withExtra(r.options.tags, stateTags)) {
                List<String> inc = new ArrayList<>(q.tags.inc);
                if (!inc.contains(key)) inc.add(key);
                List<String> exc = new ArrayList<>(q.tags.exc);
                exc.remove(key);
                Query f = q.copy();
                f.tags = new Facet(inc, exc);
                r.tagCounts.put(key, count(base, f));
            }
            List<String> licenses = new ArrayList<>(CatalogFacets.FAMILIES);
            for (LicenseOption o : r.options.licenses) licenses.addAll(o.ids);
            for (String v : withExtra(licenses, q.licenses)) {
                Query f = q.copy();
                f.licenses = Collections.singletonList(v);
                r.licenseCounts.put(v, count(base, f));
            }
            for (String d : withExtra(r.options.deps, q.deps)) {
                Query f = q.copy();
                if (!anyEqualIgnoreCase(f.deps, d)) f.deps.add(d);
                r.depCounts.put(d, count(base, f));
            }
            for (String a : withExtra(r.options.authors, q.authors)) {
                Query f = q.copy();
                f.authors = Collections.singletonList(a);
                r.authorCounts.put(a, count(base, f));
            }
            return r;
        }

        private static List<String> withExtra(List<String> options, List<String> selected) {
            List<String> out = new ArrayList<>(options);
            for (String v : selected) if (!anyEqualIgnoreCase(options, v)) out.add(v);
            return out;
        }

        private static int count(List<CatalogModels.Package> base, Query q) {
            int n = 0;
            for (CatalogModels.Package p : base) if (matchesFilters(p, q)) n++;
            return n;
        }

        public static long updatedTime(String s) {
            String t = CatalogStrings.trim(s);
            if (t.isEmpty()) {
                return 0;
            }
            try {
                return OffsetDateTime.parse(t).toInstant().toEpochMilli();
            } catch (DateTimeParseException ignored) {
            }
            try {
                return LocalDate.parse(t).atStartOfDay(ZoneOffset.UTC).toInstant().toEpochMilli();
            } catch (DateTimeParseException ignored) {
            }
            return 0;
        }

        /**
         * The shared sorts, ties by lower-case identifier: popularity is the percentile (most popular first), then
         * updated; updated and newest are the latest first, then the percentile. Relevance is the score (with a
         * search), else the catalogue's order.
         */
        static void sortPackages(List<CatalogModels.Package> list, String key, Map<String, Integer> scores) {
            Comparator<CatalogModels.Package> popular = Comparator.comparingDouble(p -> p.percentile);
            Comparator<CatalogModels.Package> updated = (a, b) -> Long.compare(b.updatedMs, a.updatedMs);
            Comparator<CatalogModels.Package> c;
            if (SORT_POPULARITY.equals(key)) {
                c = popular.thenComparing(updated);
            } else if (SORT_UPDATED.equals(key)) {
                c = updated.thenComparing(popular);
            } else if (SORT_NEWEST.equals(key)) {
                c = Comparator.<CatalogModels.Package>comparingLong(p -> -p.createdMs).thenComparing(popular);
            } else {
                // The sort is stable: without a search (or on a tie) the list keeps the catalogue's order.
                list.sort(Comparator.comparingInt(p -> scores == null ? 0 : -scores.getOrDefault(p.identifier, 0)));
                return;
            }
            list.sort(c.thenComparing(p -> CatalogStrings.key(p.identifier)));
        }

        /** A license family and its SPDX ids (by frequency; none for "none"). */
        public static final class LicenseOption {
            final String family;
            public String family() {
                return family;
            }
            final List<String> ids;
            public List<String> ids() {
                return ids;
            }

            LicenseOption(String family, List<String> ids) {
                this.family = family;
                this.ids = Collections.unmodifiableList(ids);
            }
        }

        /** What each filter offers for pkgs. */
        public static final class Options {
            final List<String> categories = CATEGORIES;
            /** The categories, always all of them ({@link #CATEGORIES}). */
            public List<String> categories() {
                return categories;
            }
            final List<String> gv;
            /** The catalogue's game versions, newest first. */
            public List<String> gv() {
                return gv;
            }
            final List<String> tags = new ArrayList<>();
            /** Featured tags some package has (in their order), then the other tag keys by frequency. */
            public List<String> tags() {
                return tags;
            }
            final List<LicenseOption> licenses = new ArrayList<>();
            /** The families some package is under, in their order. */
            public List<LicenseOption> licenses() {
                return licenses;
            }
            final List<String> deps;
            /** Bare dependency ids by frequency. */
            public List<String> deps() {
                return deps;
            }
            final List<String> authors;
            /** Owners by frequency. */
            public List<String> authors() {
                return authors;
            }

            Options(List<String> gv, List<String> tags, List<String> licenses, List<String> deps, List<String> authors) {
                this.gv = gv;
                List<String> counted = byFrequency(tags);
                for (CatalogFacets.Featured f : CatalogFacets.FEATURED) if (counted.contains(f.id)) this.tags.add(f.id);
                for (String t : counted) if (CatalogFacets.featured(t) == null) this.tags.add(t);
                for (String fam : CatalogFacets.FAMILIES) {
                    List<String> ids = new ArrayList<>();
                    boolean found = false;
                    for (String l : licenses) {
                        if (!CatalogFacets.licenseFamily(l).equals(fam)) continue;
                        found = true;
                        if (!l.isEmpty()) ids.add(l);
                    }
                    if (found) this.licenses.add(new LicenseOption(fam, byFrequency(ids)));
                }
                this.deps = byFrequency(deps);
                this.authors = byFrequency(authors);
            }
        }

        public static Options options(List<CatalogModels.Package> pkgs) {
            Set<String> gv = new LinkedHashSet<>();
            List<String> tags = new ArrayList<>(), licenses = new ArrayList<>(), deps = new ArrayList<>(), authors = new ArrayList<>();
            for (CatalogModels.Package p : pkgs) {
                if (hidden(p)) continue;
                gv.addAll(p.gameVersions);
                tags.addAll(CatalogFacets.tagKeys(p.tags));
                licenses.add(p.license);
                deps.addAll(p.deps.keySet());
                authors.add(p.author);
            }
            List<String> games = new ArrayList<>(gv);
            games.sort((a, b) -> CatalogModels.Versions.compareVersions(b, a));
            return new Options(games, tags, licenses, deps, authors);
        }

        /** Values by how often they occur, then by name. */
        static List<String> byFrequency(List<String> values) {
            Map<String, Integer> n = new LinkedHashMap<>();
            for (String v : values) n.merge(v, 1, Integer::sum);
            List<String> keys = new ArrayList<>(n.keySet());
            keys.sort(Comparator.<String>comparingInt(k -> -n.get(k)).thenComparing(TEXT_ORDER));
            return keys;
        }
    }

    static CatalogException unavailable(String detail, Throwable cause) {
        return new CatalogException(CatalogException.ERR_PKG_INDEX_UNAVAILABLE, detail, cause);
    }

    static CatalogException notFound(String detail) {
        return new CatalogException(CatalogException.ERR_PKG_NOT_FOUND, detail, null);
    }
}
