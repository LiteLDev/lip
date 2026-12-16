package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.engine.Cancel;

import java.io.File;
import java.io.IOException;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.atomic.AtomicBoolean;

import okhttp3.Interceptor;
import okhttp3.MediaType;
import okhttp3.OkHttpClient;
import okhttp3.Protocol;
import okhttp3.Response;
import okhttp3.ResponseBody;

/** A catalogue over its environment ({@link CatalogEnv}): what it fetches, keeps on disk and logs. */
public class CatalogLoadTest {
    @Rule
    public final TemporaryFolder tmp = new TemporaryFolder();

    private static final String BASE = Catalog.Client.DEFAULT_BASE_URL;

    /**
     * Serves levimc.org/api/v5/mods/ from the shared fixture, with the file of LeviLamina and the files of the
     * versions of the client from conformance/; offline when told.
     */
    private static final class Site implements Interceptor {
        final List<String> requests = new CopyOnWriteArrayList<>();
        final AtomicBoolean offline = new AtomicBoolean();

        @Override
        public Response intercept(Chain chain) throws IOException {
            String url = chain.request().url().toString();
            requests.add(url + " " + chain.request().header("User-Agent"));
            if (offline.get()) throw new IOException("offline");
            String body = null;
            if (url.startsWith(BASE)) {
                String path = url.substring(BASE.length());
                if (path.equals("github.com/LiteLDev/LeviLamina/index.json")) {
                    body = Fixtures.conformanceText(Fixtures.LEVILAMINA);
                } else if (path.equals("github.com/x/noid/index.json")) {
                    body = "{\"name\": \"NoId\", \"versions\": [{\"version\": \"1.0.0\", \"variants\": "
                            + "{\"\": [{\"side\": \"client\", \"platform\": \"win-x64\"}]}}]}";
                } else {
                    try {
                        body = Fixtures.siteText(path);
                    } catch (IllegalStateException missing) {
                        body = null;
                    }
                }
            } else if (url.equals(ClientVersions.GDK_URL)) {
                body = org.levimc.lip.Conformance.text("mc/gdk-versions.json");
            } else if (url.equals(ClientVersions.ANDROID_URL)) {
                body = org.levimc.lip.Conformance.text("mc/android-versions.json");
            }
            return new Response.Builder().request(chain.request()).protocol(Protocol.HTTP_1_1)
                    .code(body == null ? 404 : 200).message(body == null ? "Not Found" : "OK")
                    .body(ResponseBody.create(body == null ? "" : body, MediaType.get("application/json"))).build();
        }
    }

    private CatalogEnv env(File data, Site site, List<String> warnings) {
        return CatalogEnv.builder("win-x64").dataDir(data)
                .http(new OkHttpClient.Builder().addInterceptor(site).build())
                .logger((m, t) -> warnings.add(m)).userAgent("lip-sdk-test").build();
    }

    @Test
    public void loadsTheCatalogueAndKeepsACopy() throws Exception {
        File data = tmp.newFolder("data");
        Site site = new Site();
        List<String> warnings = new ArrayList<>();
        Catalog c = new Catalog(env(data, site, warnings));
        Catalog.Result r = c.load(new Cancel(), false);
        assertFalse(r.stale);
        assertNull(r.error);
        // Arke and LegacyScriptEngine have a client entry for win-x64 and a file in the fixture.
        assertNotNull(r.index.find("LiteLDev/Arke"));
        assertNotNull(r.index.find("github.com/LiteLDev/LegacyScriptEngine"));
        assertNull("server only", r.index.find("github.com/IceBlcokMC/PLand"));
        assertTrue(new File(data, Catalog.CACHE_FILE).isFile());
        assertTrue(site.requests.get(0), site.requests.get(0).endsWith("index.json lip-sdk-test"));

        // A second catalogue over the same data directory reads the fresh copy without the network.
        site.offline.set(true);
        Catalog again = new Catalog(env(data, site, warnings));
        int before = site.requests.size();
        Catalog.Result cached = again.load(new Cancel(), false);
        assertEquals(before, site.requests.size());
        assertEquals(r.index.size(), cached.index.size());
        assertEquals(r.index.size(), again.offlineIndex().size());

        // A refresh that fails keeps the copy, stale, with the failure.
        Catalog.Result stale = again.load(new Cancel(), true);
        assertTrue(stale.stale);
        assertEquals(CatalogException.ERR_PKG_INDEX_UNAVAILABLE, stale.error.code());
    }

    @Test
    public void aFileWithoutAnIdIsThatOfItsUrl() throws Exception {
        Catalog c = new Catalog(env(null, new Site(), new ArrayList<>()));
        assertEquals("github.com/x/noid", c.fetchDetail(new Cancel(), "x/noid", false).id);
        assertEquals("NoId", c.findPackage(new Cancel(), "github.com/x/noid").name);
        try {
            c.fetchDetail(new Cancel(), "x/missing", false);
            fail("found");
        } catch (CatalogException e) {
            assertEquals(CatalogException.ERR_PKG_NOT_FOUND, e.code());
        }
    }

    @Test
    public void failsWithoutACatalogue() throws Exception {
        Site site = new Site();
        site.offline.set(true);
        Catalog c = new Catalog(env(null, site, new ArrayList<>()));
        try {
            c.load(new Cancel(), false);
            fail("loaded");
        } catch (CatalogException e) {
            assertEquals(CatalogException.ERR_PKG_INDEX_UNAVAILABLE, e.code());
        }
        assertNull(c.offlineIndex());
        Cancel cancelled = new Cancel();
        cancelled.cancel();
        try {
            c.load(cancelled, false);
            fail("loaded");
        } catch (CatalogException e) {
            assertEquals(CatalogException.ERR_PKG_TASK_CANCELLED, e.code());
        }
    }

    @Test
    public void readsTheLoaderList() throws Exception {
        Site site = new Site();
        Catalog c = new Catalog(env(tmp.newFolder("data"), site, new ArrayList<>()));
        LoaderDbClient.Result r = c.loaderDb().load(new Cancel(), false);
        // The file of LeviLamina of conformance/catalog/mods/ (its loader list is conformance/catalog/loaderlist.json).
        List<String> v60 = java.util.Arrays.asList("26.60.14", "26.60.13", "26.60.12", "26.60.11", "26.60.10", "26.60.9",
                "26.60.8", "26.60.7", "26.60.6", "26.60.5", "26.60.4", "26.60.3", "26.60.2", "26.60.1", "26.60.0");
        assertEquals(v60, r.db.versions("1.26.60.05"));
        assertEquals(v60, c.loaderDb().supportedVersions(new Cancel(), "1.26.60.5"));
        assertEquals(1, site.requests.size());
        assertEquals(BASE + "github.com/LiteLDev/LeviLamina/index.json lip-sdk-test", site.requests.get(0));
    }

    /**
     * levimc.org on a local server, for the HTTP cache to see real responses: serves the file of LeviLamina and the
     * files of the versions of the client from conformance/.
     */
    private static final class LocalSite implements AutoCloseable {
        final com.sun.net.httpserver.HttpServer server;
        final List<String> requests = new CopyOnWriteArrayList<>();

        LocalSite() throws IOException {
            server = com.sun.net.httpserver.HttpServer.create(new java.net.InetSocketAddress("127.0.0.1", 0), 0);
            server.createContext("/", x -> {
                String path = x.getRequestURI().getPath();
                requests.add(path);
                String body = null;
                if (path.equals("/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json")) {
                    body = Fixtures.conformanceText(Fixtures.LEVILAMINA);
                } else if (path.equals("/api/v5/mc/gdk/versions/index.json")) {
                    body = org.levimc.lip.Conformance.text("mc/gdk-versions.json");
                } else if (path.equals("/api/v5/mc/android/versions/index.json")) {
                    body = org.levimc.lip.Conformance.text("mc/android-versions.json");
                }
                byte[] b = body == null ? new byte[0] : body.getBytes(java.nio.charset.StandardCharsets.UTF_8);
                x.getResponseHeaders().add("Content-Type", "application/json");
                x.sendResponseHeaders(body == null ? 404 : 200, b.length == 0 ? -1 : b.length);
                try (java.io.OutputStream o = x.getResponseBody()) {
                    o.write(b);
                }
            });
            server.start();
        }

        /** An environment whose requests to levimc.org go to this server, through an HTTP cache in dir. */
        CatalogEnv env(File dir) {
            int port = server.getAddress().getPort();
            Interceptor local = chain -> chain.proceed(chain.request().newBuilder()
                    .url(chain.request().url().newBuilder().scheme("http").host("127.0.0.1").port(port).build()).build());
            return CatalogEnv.builder("android-arm64")
                    .http(new OkHttpClient.Builder().cache(new okhttp3.Cache(dir, 10L * 1024 * 1024)).addInterceptor(local).build())
                    .logger((m, t) -> { }).userAgent("lip-sdk-test").build();
        }

        @Override
        public void close() {
            server.stop(0);
        }
    }

    @Test
    public void readsTheFilesOfTheClientBelowAnotherBaseUrl() throws Exception {
        assertEquals(ClientVersions.GDK_URL, ClientVersions.url("win-x64"));
        assertEquals(ClientVersions.ANDROID_URL, ClientVersions.url(" ", "android-x86"));
        assertEquals("http://mc.test/v5/gdk/versions/index.json", ClientVersions.url("http://mc.test/v5//", "WIN-X64"));
        assertNull(ClientVersions.url("http://mc.test/v5/", "linux-x64"));
        try (LocalSite site = new LocalSite()) {
            String origin = "http://127.0.0.1:" + site.server.getAddress().getPort();
            // No interceptor: only a URL built from the base URLs reaches the local site.
            CatalogEnv env = CatalogEnv.builder("android-arm64").http(new OkHttpClient())
                    .logger((m, t) -> { }).userAgent("lip-sdk-test").build();
            Catalog c = new Catalog(env, origin + "/api/v5/mods/", origin + "/api/v5/mc");
            assertEquals(origin + "/api/v5/mc/android/versions/index.json", c.clientVersions().urlOf("android-arm64"));
            assertEquals(ClientVersions.read("android-arm64", org.levimc.lip.Conformance.text("mc/android-versions.json")),
                    c.clientVersions().load(new Cancel(), false));
            assertEquals(java.util.Collections.singletonList("/api/v5/mc/android/versions/index.json"), site.requests);
            assertEquals("the two-argument catalogue reads levimc.org's", ClientVersions.GDK_URL,
                    new Catalog(env, origin + "/api/v5/mods/").clientVersions().urlOf("win-x64"));
        }
    }

    @Test
    public void readsTheFilesOfTheClientThroughTheHttpCache() throws Exception {
        File cache = tmp.newFolder("http-cache");
        List<ClientVersions.Version> android;
        LoaderDbClient.Result ll;
        CatalogEnv offline;
        try (LocalSite site = new LocalSite()) {
            CatalogEnv env = site.env(cache);
            android = new ClientVersions(env).load(new Cancel(), false);
            assertFalse(android.isEmpty());
            assertEquals(ClientVersions.read("android-arm64", org.levimc.lip.Conformance.text("mc/android-versions.json")), android);
            assertEquals(java.util.Collections.singletonList("/api/v5/mc/android/versions/index.json"), site.requests);
            List<ClientVersions.Version> windows = new ClientVersions(env).load(new Cancel(), "WIN-x64", false);
            assertEquals(ClientVersions.read("win-x64", org.levimc.lip.Conformance.text("mc/gdk-versions.json")), windows);
            List<ClientVersions.Version> releases = ClientVersions.releases(windows);
            assertTrue(releases.size() < windows.size());
            for (ClientVersions.Version v : releases) assertFalse(v.toString(), v.isBeta());
            assertTrue("no file for linux", new ClientVersions(env).load(new Cancel(), "linux-x64", false).isEmpty());
            assertEquals("no request for linux", 2, site.requests.size());
            ll = new LoaderDbClient(env).load(new Cancel(), false);
            assertFalse(ll.db.isEmpty());
            assertEquals("/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json", site.requests.get(2));
            offline = site.env(cache);
        }

        // Offline, the copies of the cache, however old.
        assertEquals(android, new ClientVersions(offline).load(new Cancel(), true));
        assertEquals(ll.db, new LoaderDbClient(offline).load(new Cancel(), true).db);

        // Without a copy, the failure.
        CatalogEnv empty;
        try (LocalSite gone = new LocalSite()) {
            empty = gone.env(tmp.newFolder("empty-cache"));
        }
        try {
            new ClientVersions(empty).load(new Cancel(), false);
            fail("loaded");
        } catch (CatalogException e) {
            assertEquals(CatalogException.ERR_PKG_INDEX_UNAVAILABLE, e.code());
        }
        try {
            new LoaderDbClient(empty).load(new Cancel(), false);
            fail("loaded");
        } catch (CatalogException e) {
            assertEquals(CatalogException.ERR_FETCH_LL_DB, e.code());
        }
    }

    @Test
    public void theDefaultCatalogueIsSetOnce() {
        Catalog.setDefault(null);
        try {
            Catalog.get();
            fail("no default");
        } catch (IllegalStateException expected) {
            // not initialised
        }
        Catalog c = Catalog.init(CatalogEnv.builder("android-arm64").build());
        assertTrue(c == Catalog.get());
        assertTrue(c.loaderDb() == LoaderDbClient.get());
        Catalog.setDefault(null);
        try {
            CatalogEnv.builder(" ");
            fail("no platform");
        } catch (IllegalArgumentException expected) {
            // a platform is required
        }
    }
}
