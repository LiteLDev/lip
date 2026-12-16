package org.levimc.lip.catalog;

import com.google.gson.JsonElement;
import com.google.gson.JsonParser;

import org.levimc.lip.engine.Cancel;

import java.util.List;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.locks.ReentrantLock;

/**
 * Reads the loader list ({@link LoaderDb}) from the file of LeviLamina of the catalogue
 * ({@code https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json}), through the HTTP cache of
 * {@link CatalogEnv#http()} as the files of the catalogue are kept (lip-catalog(7), "Files"), and keeps the last one
 * read in memory. {@link Catalog#loaderDb()} gives the one of a catalogue.
 */
public final class LoaderDbClient {
    /** The id whose file of the catalogue, the file of LeviLamina, the loader list is read from. */
    public static final String LEVILAMINA_ID = "github.com/LiteLDev/LeviLamina";
    public static final long REQUEST_TIMEOUT_MS = CatalogEnv.FILE_TIMEOUT_MS;
    /** How long a failed fetch is remembered: loads meanwhile answer without the network. */
    public static final long RETRY_AFTER_MS = TimeUnit.MINUTES.toMillis(2);

    public static final class Result {
        final LoaderDb db;
        public LoaderDb db() {
            return db;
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

        Result(LoaderDb db, long fetchedAtMs, boolean stale, CatalogException error) {
            this.db = db;
            this.fetchedAtMs = fetchedAtMs;
            this.stale = stale;
            this.error = error;
        }
    }

    private final CatalogEnv env;
    private final String url;
    private final ReentrantLock lock = new ReentrantLock();
    private volatile Result memory;
    private CatalogException lastFailure;
    private long lastFailureAt;

    /** A client of the file of LeviLamina of levimc.org. */
    public LoaderDbClient(CatalogEnv env) {
        this(env, Catalog.Client.DEFAULT_BASE_URL);
    }

    /** A client of the file of LeviLamina of the catalogue whose files are below baseUrl. */
    public LoaderDbClient(CatalogEnv env, String baseUrl) {
        if (env == null) throw new IllegalArgumentException("no environment");
        this.env = env;
        String base = baseUrl == null || baseUrl.trim().isEmpty() ? Catalog.Client.DEFAULT_BASE_URL : baseUrl.trim();
        this.url = Catalog.Index.detailUrl(base, LEVILAMINA_ID);
    }

    /** The URL of the file of LeviLamina. */
    public String url() {
        return url;
    }

    /** The loader list of the default catalogue ({@link Catalog#get()}). */
    public static LoaderDbClient get() {
        return Catalog.get().loaderDb();
    }

    public Result cached() {
        return memory;
    }

    /** The file of LeviLamina; refresh revalidates a copy that the HTTP cache holds as fresh. */
    CatalogModels.Detail fetchDetail(boolean refresh, Cancel c) throws CatalogException {
        String body = env.readFile(c, url, refresh, CatalogException.ERR_FETCH_LL_DB);
        try {
            JsonElement doc = JsonParser.parseString(body);
            if (!doc.isJsonObject()) throw new IllegalArgumentException("not a JSON object");
            return CatalogModels.Detail.parse(body);
        } catch (RuntimeException e) {
            throw new CatalogException(CatalogException.ERR_FETCH_LL_DB, url + ": " + CatalogStrings.message(e), e);
        }
    }

    public Result load(boolean refresh, Cancel c) throws CatalogException {
        Result m = memory;
        if (!refresh && fresh(m)) {
            return m;
        }
        acquire(c);
        try {
            m = memory;
            if (!refresh && fresh(m)) {
                return m;
            }
            if (!refresh && lastFailure != null && System.currentTimeMillis() - lastFailureAt < RETRY_AFTER_MS) {
                if (m != null) return m;
                throw lastFailure;
            }
            try {
                Result r = new Result(LoaderDb.fromDetail(fetchDetail(refresh, c)), System.currentTimeMillis(), false, null);
                memory = r;
                lastFailure = null;
                return r;
            } catch (CatalogException e) {
                if (e.code().equals(CatalogException.ERR_PKG_TASK_CANCELLED)) throw e;
                lastFailure = e;
                lastFailureAt = System.currentTimeMillis();
                if (m == null) throw e;
                return memory = new Result(m.db, m.fetchedAtMs, true, e);
            }
        } finally {
            lock.unlock();
        }
    }

    /** Whether a list read is used again without reading the cache: it was read less than 10 minutes ago. */
    private static boolean fresh(Result m) {
        return m != null && !m.stale && Catalog.fresh(m.fetchedAtMs, System.currentTimeMillis());
    }

    /** The versions of LeviLamina the loader list has for the game of an instance {@code mcVersion}, in the order of the file. */
    public List<String> supportedVersions(String mcVersion, Cancel c) throws CatalogException {
        return load(false, c).db.versions(mcVersion);
    }

    private void acquire(Cancel c) throws CatalogException {
        while (true) {
            CatalogStrings.check(c);
            try {
                if (lock.tryLock(100, TimeUnit.MILLISECONDS)) {
                    return;
                }
            } catch (InterruptedException e) {
                Thread.currentThread().interrupt();
                throw CatalogException.cancelled();
            }
        }
    }
}
