package org.levimc.lip.catalog;

import org.levimc.lip.engine.Cancel;
import org.levimc.lip.host.EnvProxy;

import java.io.File;
import java.util.concurrent.Executor;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.ThreadFactory;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;

import okhttp3.Cache;
import okhttp3.Call;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.Response;
import okhttp3.ResponseBody;

/**
 * What the catalogue ({@link Catalog}), the loader list ({@link LoaderDbClient}) and the versions of the client
 * ({@link ClientVersions}) need from the program that uses them, supplied once when it builds them instead of being
 * read from global state:
 * <ul>
 *     <li>{@link Builder#platform}: the platform of the instances, a runtime identifier such as
 *     {@code "android-arm64"} (required); only the client entries of this platform are offered.</li>
 *     <li>{@link Builder#dataDir}: the directory of the copy of the catalogue on disk ({@code catalog.v5.json});
 *     none keeps it in memory only.</li>
 *     <li>{@link Builder#http}: the HTTP client; give it an HTTP cache ({@link okhttp3.Cache}), as the catalogue
 *     revalidates its files with {@code Cache-Control: max-age=0}, and the file of LeviLamina and the versions of
 *     the client are read from the cache when levimc.org does not answer. The default has one in
 *     {@code <dataDir>/http-cache} when a data directory is given, and sends its requests through the proxy that the
 *     environment variables {@code http_proxy}, {@code https_proxy}, {@code all_proxy} and {@code no_proxy} (or
 *     their uppercase names) name, or through that of the system without them.</li>
 *     <li>{@link Builder#executor}: runs the loads of the catalogue and its parallel fetches, which wait for each
 *     other, so it must run several tasks at once (not a single thread); the default is a cached pool of daemon
 *     threads.</li>
 *     <li>{@link Builder#logger}: told what fails without failing an operation; the default writes to
 *     {@code System.err}.</li>
 *     <li>{@link Builder#userAgent}: the User-Agent of every request.</li>
 * </ul>
 * LeviLauncher for Android builds one from its {@code PackageService}: {@code PackageService.EXECUTOR},
 * {@code dataDir()}, {@code cachedHttp()}, {@code rid()} and a logger over {@code warn}.
 */
public final class CatalogEnv {
    /** Told what fails without failing an operation. */
    public interface Logger {
        void warn(String message, Throwable error);
    }

    /** Reads a response; it is closed afterwards. */
    public interface BodyReader<T> {
        T read(Response response) throws Exception;
    }

    public static final String DEFAULT_USER_AGENT = "lip-sdk";

    private final String platform;
    private final File dataDir;
    private final OkHttpClient http;
    private final Executor executor;
    private final Logger logger;
    private final String userAgent;

    private CatalogEnv(Builder b) {
        this.platform = b.platform;
        this.dataDir = b.dataDir;
        this.http = b.http != null ? b.http : defaultHttp(b.dataDir);
        this.executor = b.executor != null ? b.executor : defaultExecutor();
        this.logger = b.logger != null ? b.logger : (m, t) -> System.err.println("W/lip: " + m + (t == null ? "" : ": " + t));
        this.userAgent = b.userAgent != null && !b.userAgent.trim().isEmpty() ? b.userAgent.trim() : DEFAULT_USER_AGENT;
    }

    public static Builder builder(String platform) {
        return new Builder(platform);
    }

    public static final class Builder {
        private final String platform;
        private File dataDir;
        private OkHttpClient http;
        private Executor executor;
        private Logger logger;
        private String userAgent;

        private Builder(String platform) {
            if (platform == null || platform.trim().isEmpty()) throw new IllegalArgumentException("no platform");
            this.platform = platform.trim();
        }

        public Builder dataDir(File dir) {
            this.dataDir = dir;
            return this;
        }

        public Builder http(OkHttpClient client) {
            this.http = client;
            return this;
        }

        public Builder executor(Executor executor) {
            this.executor = executor;
            return this;
        }

        public Builder logger(Logger logger) {
            this.logger = logger;
            return this;
        }

        public Builder userAgent(String userAgent) {
            this.userAgent = userAgent;
            return this;
        }

        public CatalogEnv build() {
            return new CatalogEnv(this);
        }
    }

    /** The platform of the instances (a runtime identifier). */
    public String platform() {
        return platform;
    }

    /** The directory of the copy of the catalogue on disk; null when none. */
    public File dataDir() {
        return dataDir;
    }

    public OkHttpClient http() {
        return http;
    }

    public Executor executor() {
        return executor;
    }

    public String userAgent() {
        return userAgent;
    }

    public void warn(String message, Throwable error) {
        try {
            logger.warn(message, error);
        } catch (RuntimeException ignored) {
            // a logger never fails an operation
        }
    }

    /**
     * GETs {@code url} with {@link #http()} ({@code cacheControl}: the request's Cache-Control, or null), failing
     * after {@code timeoutMs} (0: never) or once {@code cancel} (or null: never) fires.
     */
    public <T> T get(Cancel cancel, String url, String cacheControl, long timeoutMs, BodyReader<T> reader) throws Exception {
        Request.Builder rb = new Request.Builder().url(url).header("User-Agent", userAgent);
        if (cacheControl != null) rb.header("Cache-Control", cacheControl);
        Call call = http.newCall(rb.build());
        if (timeoutMs > 0) call.timeout().timeout(timeoutMs, TimeUnit.MILLISECONDS);
        try (Cancel.Handle ignored = cancel == null ? null : cancel.onCancel(call::cancel);
             Response resp = call.execute()) {
            return reader.read(resp);
        }
    }

    /** How long {@link #readFile} waits for a file. */
    static final long FILE_TIMEOUT_MS = 10_000;

    /**
     * The text of a file of levimc.org read through the HTTP cache of {@link #http()}, as the files of the catalogue
     * are kept (lip-catalog(7), "Files"): a copy that the cache holds as fresh is read without the network, and
     * {@code refresh} revalidates it; when the request fails, or answers with another status than 200, the copy that
     * the cache holds, however old it is.
     *
     * @throws CatalogException {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fires; otherwise {@code code}, when
     *                          neither the network nor the cache has the file
     */
    String readFile(Cancel cancel, String url, boolean refresh, String code) throws CatalogException {
        String lastMsg = "no answer from " + url;
        Throwable last = null;
        for (String cacheControl : new String[]{refresh ? "no-cache" : null, "only-if-cached, max-stale=2147483647"}) {
            CatalogStrings.check(cancel);
            try {
                String body = get(cancel, url, cacheControl, FILE_TIMEOUT_MS, CatalogEnv::text);
                if (body != null) return body;
            } catch (Exception e) {
                last = e;
                lastMsg = CatalogStrings.message(e);
            }
        }
        CatalogStrings.check(cancel);
        throw new CatalogException(code, lastMsg, last);
    }

    /** The body of a 200 response as text; null for another status. */
    public static String text(Response r) throws java.io.IOException {
        ResponseBody b = r.body();
        return r.code() == 200 && b != null ? b.string() : null;
    }

    private static OkHttpClient defaultHttp(File dataDir) {
        OkHttpClient.Builder b = new OkHttpClient.Builder().connectTimeout(15, TimeUnit.SECONDS).readTimeout(30, TimeUnit.SECONDS);
        if (dataDir != null) b.cache(new Cache(new File(dataDir, "http-cache"), 10L * 1024 * 1024));
        // The proxy of the environment variables http_proxy, https_proxy, all_proxy and no_proxy; without them, requests
        // go directly. The SDK reads no proxy of the system: a host with one gives its own client (host.Environment).
        EnvProxy proxy = EnvProxy.read(System::getenv);
        if (proxy != null) b.proxySelector(proxy).proxyAuthenticator(proxy);
        else b.proxy(java.net.Proxy.NO_PROXY);
        return b.build();
    }

    private static volatile ExecutorService sharedExecutor;

    private static Executor defaultExecutor() {
        ExecutorService e = sharedExecutor;
        if (e == null) {
            synchronized (CatalogEnv.class) {
                if ((e = sharedExecutor) == null) {
                    AtomicInteger n = new AtomicInteger();
                    ThreadFactory f = r -> {
                        Thread t = new Thread(r, "lip-catalog-" + n.incrementAndGet());
                        t.setDaemon(true);
                        return t;
                    };
                    sharedExecutor = e = Executors.newCachedThreadPool(f);
                }
            }
        }
        return e;
    }
}
