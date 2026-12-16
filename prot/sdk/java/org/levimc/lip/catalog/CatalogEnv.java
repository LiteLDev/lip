// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import java.io.File;
import java.util.concurrent.Executor;

import okhttp3.OkHttpClient;
import okhttp3.Response;

import org.levimc.lip.engine.Cancel;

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
    private CatalogEnv() { throw new UnsupportedOperationException(); }

    /** Told what fails without failing an operation. */
    public interface Logger {
        void warn(String message, Throwable error);
    }

    /** Reads a response; it is closed afterwards. */
    public interface BodyReader<T> {
        T read(Response response) throws Exception;
    }

    public static final class Builder {
        private Builder() { throw new UnsupportedOperationException(); }

        public Builder dataDir(File dir) { throw new UnsupportedOperationException(); }

        public Builder http(OkHttpClient client) { throw new UnsupportedOperationException(); }

        public Builder executor(Executor executor) { throw new UnsupportedOperationException(); }

        public Builder logger(Logger logger) { throw new UnsupportedOperationException(); }

        public Builder userAgent(String userAgent) { throw new UnsupportedOperationException(); }

        public CatalogEnv build() { throw new UnsupportedOperationException(); }
    }

    public static final String DEFAULT_USER_AGENT = "lip-sdk";

    public static Builder builder(String platform) { throw new UnsupportedOperationException(); }

    /** The platform of the instances (a runtime identifier). */
    public String platform() { throw new UnsupportedOperationException(); }

    /** The directory of the copy of the catalogue on disk; null when none. */
    public File dataDir() { throw new UnsupportedOperationException(); }

    public OkHttpClient http() { throw new UnsupportedOperationException(); }

    public Executor executor() { throw new UnsupportedOperationException(); }

    /**
     * GETs {@code url} with {@link #http()} ({@code cacheControl}: the request's Cache-Control, or null), failing
     * after {@code timeoutMs} (0: never) or once {@code cancel} (or null: never) fires.
     */
    public <T> T get(String url, String cacheControl, long timeoutMs, BodyReader<T> reader, Cancel cancel) throws Exception { throw new UnsupportedOperationException(); }
}
