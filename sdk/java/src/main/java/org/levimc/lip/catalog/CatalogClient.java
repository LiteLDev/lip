package org.levimc.lip.catalog;

import java.io.File;
import java.io.IOException;
import java.io.Reader;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.time.Instant;
import java.time.OffsetDateTime;
import java.time.format.DateTimeParseException;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;

import com.google.gson.JsonElement;
import com.google.gson.JsonParser;

import okhttp3.Call;
import okhttp3.HttpUrl;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.Response;
import okhttp3.ResponseBody;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;
import org.levimc.lip.internal.ClientVersionsCore;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.VersionsInternal;
import org.levimc.lip.internal.catalog.CatalogWire;
import org.levimc.lip.internal.toml.TextFormats;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

/** A client of the levimc.org catalogue (prot/lip-sdk.3.scd, "catalog"; prot/lip-catalog.7.scd). */
public final class CatalogClient {
    static final String DEFAULT_BASE_URL = "https://levimc.org/api/v5/mods/";
    static final int DEFAULT_MAX_AGE = 600;
    private static final int WORKERS = 8;
    private static final long INDEX_TIMEOUT_MS = 30_000;
    private static final long REQUEST_TIMEOUT_MS = 20_000;
    private static final long FUTURE_SKEW_MS = 60_000;
    private static final String CACHE_FILE = "catalog.v5.json";

    private static final ExecutorService SHARED_POOL = Executors.newCachedThreadPool(r -> {
        Thread t = new Thread(r, "lip-catalog");
        t.setDaemon(true);
        return t;
    });

    private final URI baseUrl;
    private final String baseUrlString;
    private final String side;
    private final String platform;
    private final int maxAge;
    private final OkHttpClient http;
    private final String userAgent;
    private final File cacheFile;
    private final Object lock = new Object();
    private CatalogIndex memory;
    private final Map<String, Detail> directCache = new LinkedHashMap<String, Detail>(16, 0.75f, true) {
        @Override
        protected boolean removeEldestEntry(Map.Entry<String, Detail> eldest) {
            return size() > 20;
        }
    };

    CatalogClient(URI baseUrl, String side, String platform, int maxAge, Host host) {
        this.baseUrl = baseUrl;
        this.baseUrlString = baseUrl.toString().replaceAll("/+$", "") + "/";
        this.side = side;
        this.platform = platform;
        this.maxAge = maxAge;
        this.http = host.environment().transport();
        this.userAgent = host.environment().userAgent();
        File cacheDir = host.environment().cacheDir();
        this.cacheFile = cacheDir == null ? null : new File(cacheDir, CACHE_FILE);
    }

    public URI baseUrl() {
        return baseUrl;
    }

    public String side() {
        return side;
    }

    public String platform() {
        return platform;
    }

    public int maxAge() {
        return maxAge;
    }

    public CatalogIndex load(boolean refresh, Cancel cancel) throws LipException {
        checkCancel(cancel);
        synchronized (lock) {
            if (!refresh && memory != null && !memory.stale() && fresh(memory.fetched().toEpochMilli())) {
                return memory;
            }
        }
        List<CatalogWire.DetailDoc> cachedDocs = Collections.emptyList();
        long fetchedAt = 0;
        if (cacheFile != null && cacheFile.isFile()) {
            try {
                CatalogWire.CacheDoc doc = loadCacheFile(cacheFile);
                cachedDocs = doc.details;
                fetchedAt = parseInstantMs(doc.fetchedAt);
                if (!refresh && fresh(fetchedAt)) {
                    List<Package> pkgs = CatalogOps.buildPackages(cachedDocs, side, platform);
                    CatalogIndex idx = new CatalogIndex(pkgs, Instant.ofEpochMilli(fetchedAt), false);
                    synchronized (lock) {
                        memory = idx;
                    }
                    return idx;
                }
            } catch (IOException ignored) {
            }
        }

        Map<String, CatalogWire.DetailDoc> prev = new HashMap<>();
        for (CatalogWire.DetailDoc d : cachedDocs) prev.put(d.id, d);

        try {
            List<CatalogWire.DetailDoc> freshDocs = fetchDetails(prev, cancel);
            long at = System.currentTimeMillis();
            if (cacheFile != null) {
                try {
                    saveCacheFile(cacheFile, freshDocs, at);
                } catch (IOException ignored) {
                }
            }
            List<Package> pkgs = CatalogOps.buildPackages(freshDocs, side, platform);
            CatalogIndex idx = new CatalogIndex(pkgs, Instant.ofEpochMilli(at), false);
            synchronized (lock) {
                memory = idx;
            }
            return idx;
        } catch (LipException e) {
            if (ErrorCodes.ERR_PKG_TASK_CANCELLED.equals(e.code())) throw e;
            if (!cachedDocs.isEmpty()) {
                List<Package> pkgs = CatalogOps.buildPackages(cachedDocs, side, platform);
                CatalogIndex stale = new CatalogIndex(pkgs, Instant.ofEpochMilli(fetchedAt), true);
                synchronized (lock) {
                    memory = stale;
                }
                return stale;
            }
            synchronized (lock) {
                if (memory != null) {
                    CatalogIndex stale = new CatalogIndex(memory.packages(), memory.fetched(), true);
                    memory = stale;
                    return stale;
                }
            }
            throw e;
        }
    }

    public Detail detail(String id, Cancel cancel) throws LipException {
        checkCancel(cancel);
        String key = CatalogOps.lookupKey(id);
        synchronized (lock) {
            Detail cached = directCache.get(key);
            if (cached != null) return cached;
        }
        String normalized = CatalogOps.normalizeDetailId(id);
        CatalogWire.DetailDoc doc = fetchDetailRaw(normalized, cancel);
        Detail detail = CatalogOps.toDetail(doc);
        synchronized (lock) {
            directCache.put(key, detail);
        }
        return detail;
    }

    public Map<String, Stats> stats(Cancel cancel) throws LipException {
        checkCancel(cancel);
        CatalogWire.IndexDoc doc = fetchIndexDoc(cancel);
        return CatalogOps.computeStats(doc);
    }

    public List<String> versionList(String id, Cancel cancel) throws LipException {
        Detail d = detail(id, cancel);
        List<String> out = new ArrayList<>();
        for (DetailVersion v : d.versions()) {
            if (v != null && v.version() != null && !v.version().isEmpty()) out.add(v.version());
        }
        return Collections.unmodifiableList(out);
    }

    public List<GameVersion> gameVersions(String side, String platform, Cancel cancel) throws LipException {
        checkCancel(cancel);
        String mcBase = mcBaseUrl();
        String url;
        if ("server".equals(side)) {
            url = ClientVersionsCore.serverUrl(mcBase, platform);
        } else if ("client".equals(side)) {
            url = ClientVersionsCore.url(mcBase, platform);
        } else {
            return Collections.emptyList();
        }
        if (url == null) return Collections.emptyList();
        String json = readUrl(url, REQUEST_TIMEOUT_MS, cancel, ErrorCodes.ERR_PKG_INDEX_UNAVAILABLE);
        return readGameVersions(side, platform, json);
    }

    public LoaderList loaderList(Cancel cancel) throws LipException {
        checkCancel(cancel);
        try {
            Detail d = detail(SourceChecks.LEVILAMINA, cancel);
            return LoaderList.fromDetail(d);
        } catch (LipException e) {
            if (ErrorCodes.ERR_PKG_TASK_CANCELLED.equals(e.code())) throw e;
            throw new LipException(ErrorCodes.ERR_FETCH_LL_DB, e.getMessage(), e);
        }
    }

    // ---- Internal fetch helpers ----

    private boolean fresh(long atMs) {
        long now = System.currentTimeMillis();
        long maxAgeMs = maxAge * 1000L;
        return now - atMs < maxAgeMs && atMs < now + FUTURE_SKEW_MS;
    }

    private String mcBaseUrl() {
        String s = baseUrlString.replaceAll("/+$", "");
        if (s.endsWith("/mods")) {
            return s.substring(0, s.length() - "/mods".length()) + "/mc/";
        }
        return ClientVersionsCore.DEFAULT_BASE_URL;
    }

    static List<GameVersion> readGameVersions(String side, String platform, String json) {
        List<GameVersion> out = new ArrayList<>();
        JsonElement doc;
        try {
            doc = JsonParser.parseString(json == null ? "" : json);
        } catch (RuntimeException e) {
            return out;
        }
        if (doc == null || !doc.isJsonObject()) return out;
        if ("server".equals(side)) {
            String member = ClientVersionsCore.serverMember(platform);
            JsonElement list = member == null ? null : doc.getAsJsonObject().get(member);
            if (list == null || !list.isJsonArray()) return out;
            String hint = member.endsWith("linux-x64") ? "linux" : "windows";
            for (JsonElement e : list.getAsJsonArray()) {
                if (e == null || !e.isJsonPrimitive() || !e.getAsJsonPrimitive().isString()) continue;
                GameVersion g = Versions.parseGame(e.getAsString());
                if (g != null) out.add(VersionsInternal.withBuildHint(g, hint));
            }
        } else if ("client".equals(side)) {
            for (ClientVersionsCore.ClientVersionEntry v : ClientVersionsCore.read(platform, doc)) {
                GameVersion g = VersionsInternal.parseGame(v.version, v.preview);
                if (g != null) out.add(g);
            }
        }
        return Collections.unmodifiableList(out);
    }

    private CatalogWire.IndexDoc fetchIndexDoc(Cancel cancel) throws LipException {
        String url = baseUrlString + "index.json";
        String body = readUrl(url, INDEX_TIMEOUT_MS, cancel, ErrorCodes.ERR_PKG_INDEX_UNAVAILABLE);
        try {
            CatalogWire.IndexDoc doc = CatalogWire.GSON.fromJson(body, CatalogWire.IndexDoc.class);
            if (doc == null) throw new LipException(ErrorCodes.ERR_PKG_INDEX_UNAVAILABLE, url + " is empty");
            return doc;
        } catch (RuntimeException e) {
            throw new LipException(ErrorCodes.ERR_PKG_INDEX_UNAVAILABLE, "decode " + url + ": " + e.getMessage(), e);
        }
    }

    private CatalogWire.DetailDoc fetchDetailRaw(String identifier, Cancel cancel) throws LipException {
        String u = detailUrl(baseUrlString, identifier);
        if (u.isEmpty()) throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, "invalid package id: " + identifier);
        String body = readUrl(u, REQUEST_TIMEOUT_MS, cancel, ErrorCodes.ERR_PKG_INDEX_UNAVAILABLE);
        try {
            CatalogWire.DetailDoc d = CatalogWire.GSON.fromJson(body, CatalogWire.DetailDoc.class);
            if (d == null) throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, u + " is empty");
            if (SourceChecks.trim(d.id).isEmpty()) {
                int hash = identifier.indexOf('#');
                d.id = SourceChecks.trim(hash < 0 ? identifier : identifier.substring(0, hash));
                if (d.id.isEmpty()) throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, u + " has no package id");
            }
            return d;
        } catch (RuntimeException e) {
            throw new LipException(ErrorCodes.ERR_PKG_INDEX_UNAVAILABLE, "decode " + u + ": " + e.getMessage(), e);
        }
    }

    private List<CatalogWire.DetailDoc> fetchDetails(Map<String, CatalogWire.DetailDoc> previous, Cancel parent)
            throws LipException {
        Cancel child = new Cancel().withTimeout(INDEX_TIMEOUT_MS);
        try (Cancel.Handle ignored = parent == null ? null : parent.onCancel(child::cancel)) {
            CatalogWire.IndexDoc doc;
            try {
                doc = fetchIndexDoc(child);
            } catch (LipException e) {
                throw wrapTimeout(parent, child, e);
            }
            Map<String, String> descriptions = CatalogOps.matchingMods(doc, side, platform);
            Map<String, Stats> stats = CatalogOps.computeStats(doc);
            Set<String> modpacks = CatalogOps.modpacks(doc);

            List<String> ids = new ArrayList<>(descriptions.keySet());
            int n = Math.min(WORKERS, ids.size());
            CatalogWire.DetailDoc[] results = new CatalogWire.DetailDoc[ids.size()];
            AtomicInteger next = new AtomicInteger();
            AtomicInteger fetched = new AtomicInteger();
            CountDownLatch done = new CountDownLatch(n);
            for (int w = 0; w < n; w++) {
                SHARED_POOL.execute(() -> {
                    try {
                        for (int i = next.getAndIncrement(); i < ids.size() && !child.isCancelled(); i = next.getAndIncrement()) {
                            String id = ids.get(i);
                            CatalogWire.DetailDoc d = null;
                            try {
                                d = fetchDetailRaw(id, child);
                            } catch (Exception ignored2) {
                            }
                            if (d != null) {
                                d.readmes = null;
                                fetched.incrementAndGet();
                            } else if (previous != null) {
                                d = previous.get(id);
                            }
                            if (d != null) {
                                d.catalogDescription = descriptions.get(id);
                                Stats st = stats.get(id);
                                d.catalogPercentile = st == null ? null : st.percentile();
                                d.catalogHeat = st == null ? null : st.heat();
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
                child.cancel();
                Thread.currentThread().interrupt();
                throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "interrupted", e);
            }
            if (child.isCancelled()) {
                throw wrapTimeout(parent, child, new LipException(ErrorCodes.ERR_PKG_INDEX_TIMEOUT, "timed out"));
            }
            if (!ids.isEmpty() && fetched.get() == 0) {
                throw new LipException(ErrorCodes.ERR_PKG_INDEX_UNAVAILABLE, "failed to fetch package details");
            }
            List<CatalogWire.DetailDoc> out = new ArrayList<>();
            for (CatalogWire.DetailDoc d : results) if (d != null) out.add(d);
            return out;
        }
    }

    private static LipException wrapTimeout(Cancel parent, Cancel child, LipException e) {
        if (parent != null && parent.isCancelled()) {
            return new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "cancelled", e);
        }
        if (child.isCancelled()) {
            return new LipException(ErrorCodes.ERR_PKG_INDEX_TIMEOUT, "the mod catalogue did not respond in time", e);
        }
        return e;
    }

    private String readUrl(String url, long timeoutMs, Cancel cancel, String fallbackCode) throws LipException {
        checkCancel(cancel);
        Request.Builder rb = new Request.Builder().url(url).header("Cache-Control", "max-age=0");
        if (userAgent != null && !userAgent.isEmpty()) rb.header("User-Agent", userAgent);
        Call call = http.newCall(rb.build());
        call.timeout().timeout(timeoutMs, TimeUnit.MILLISECONDS);
        try (Cancel.Handle ignored = cancel == null ? null : cancel.onCancel(call::cancel);
             Response resp = call.execute()) {
            if (resp.code() == 404) {
                throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, url + " not found");
            }
            ResponseBody body = resp.body();
            if (!resp.isSuccessful() || body == null) {
                throw new LipException(fallbackCode, "fetch " + url + ": HTTP " + resp.code());
            }
            return new String(body.bytes(), StandardCharsets.UTF_8);
        } catch (IOException e) {
            checkCancel(cancel);
            throw new LipException(fallbackCode, "fetch " + url + ": " + e.getMessage(), e);
        }
    }

    static String detailUrl(String base, String identifier) {
        HttpUrl b = HttpUrl.parse(base == null ? "" : base);
        String trimmed = SourceChecks.trim(identifier);
        int hash = trimmed.indexOf('#');
        if (hash >= 0) trimmed = trimmed.substring(0, hash);
        trimmed = trimmed.replaceFirst("(?i)^https?://", "");
        if (b == null || trimmed.isEmpty()) return "";
        HttpUrl.Builder u = b.newBuilder();
        boolean added = false;
        for (String seg : trimmed.split("/")) {
            if (!seg.isEmpty()) {
                u.addPathSegment(seg);
                added = true;
            }
        }
        return added ? u.addPathSegment("index.json").build().toString() : "";
    }

    private static CatalogWire.CacheDoc loadCacheFile(File path) throws IOException {
        try (Reader r = Files.newBufferedReader(path.toPath(), StandardCharsets.UTF_8)) {
            CatalogWire.CacheDoc d = CatalogWire.GSON.fromJson(r, CatalogWire.CacheDoc.class);
            if (d == null) throw new IOException("empty catalogue cache");
            List<CatalogWire.DetailDoc> details = new ArrayList<>();
            for (CatalogWire.DetailDoc x : CatalogWire.list(d.details)) {
                if (x != null && !SourceChecks.trim(x.id).isEmpty()) details.add(x);
            }
            d.details = details;
            return d;
        } catch (RuntimeException e) {
            throw new IOException("invalid catalogue cache: " + e.getMessage(), e);
        }
    }

    private static void saveCacheFile(File path, List<CatalogWire.DetailDoc> details, long atMs) throws IOException {
        CatalogWire.CacheDoc d = new CatalogWire.CacheDoc();
        d.fetchedAt = Instant.ofEpochMilli(atMs).toString();
        d.details = details;
        TextFormats.writeAtomically(path, CatalogWire.GSON.toJson(d).getBytes(StandardCharsets.UTF_8));
    }

    private static long parseInstantMs(String iso) throws IOException {
        try {
            return iso == null ? 0 : OffsetDateTime.parse(iso).toInstant().toEpochMilli();
        } catch (DateTimeParseException e) {
            throw new IOException("invalid time " + iso, e);
        }
    }

    private static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null) cancel.check();
    }
}
