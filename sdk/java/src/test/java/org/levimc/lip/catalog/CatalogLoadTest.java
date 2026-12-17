package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;
import org.levimc.lip.Cancel;
import org.levimc.lip.Conformance;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.TestEnvironment;
import org.levimc.lip.internal.ClientVersionsCore;

import java.io.File;
import java.io.IOException;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.atomic.AtomicBoolean;

import okhttp3.Interceptor;
import okhttp3.MediaType;
import okhttp3.OkHttpClient;
import okhttp3.Protocol;
import okhttp3.Response;
import okhttp3.ResponseBody;

/** CatalogClient loading, caching, detail, stats, loaderList, and error handling. */
public class CatalogLoadTest {
    @Rule
    public final TemporaryFolder tmp = new TemporaryFolder();

    private static final String BASE = CatalogClient.DEFAULT_BASE_URL;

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
            } else if (url.equals(ClientVersionsCore.url("win-x64"))) {
                body = Conformance.text("mc/gdk-versions.json");
            } else if (url.equals(ClientVersionsCore.url("android-arm64"))) {
                body = Conformance.text("mc/android-versions.json");
            }
            return new Response.Builder().request(chain.request()).protocol(Protocol.HTTP_1_1)
                    .code(body == null ? 404 : 200).message(body == null ? "Not Found" : "OK")
                    .body(ResponseBody.create(body == null ? "" : body, MediaType.get("application/json"))).build();
        }
    }

    private CatalogClient client(File cache, Site site) {
        TestEnvironment env = new TestEnvironment("UTC", Collections.<String>emptyList())
                .dirs(cache, cache)
                .transport(new OkHttpClient.Builder().addInterceptor(site).build());
        return Catalog.open(new CatalogOptions(null, "client", "win-x64", 600),
                new Host(null, null, null, null, env));
    }

    @Test
    public void loadsTheCatalogueAndKeepsACopy() throws Exception {
        File cache = tmp.newFolder("cache");
        Site site = new Site();
        CatalogClient c = client(cache, site);
        CatalogIndex idx = c.load(false, new Cancel());
        assertFalse(idx.stale());
        assertTrue(idx.packages().stream().anyMatch(p -> p.identifier().equals("github.com/LiteLDev/Arke")));
        assertTrue(idx.packages().stream().anyMatch(p -> p.identifier().equals("github.com/LiteLDev/LegacyScriptEngine")));
        assertFalse(idx.packages().stream().anyMatch(p -> p.identifier().equals("github.com/IceBlcokMC/PLand")));
        assertTrue(new File(cache, "catalog.v5.json").isFile());
        assertTrue(site.requests.get(0), site.requests.get(0).contains("index.json"));

        // Second client reads fresh cache without network
        site.offline.set(true);
        CatalogClient again = client(cache, site);
        int before = site.requests.size();
        CatalogIndex cached = again.load(false, new Cancel());
        assertEquals(before, site.requests.size());
        assertEquals(idx.packages().size(), cached.packages().size());
        assertFalse(cached.stale());

        // Forced refresh offline returns stale copy
        CatalogIndex stale = again.load(true, new Cancel());
        assertTrue(stale.stale());
        assertEquals(idx.packages().size(), stale.packages().size());
    }

    @Test
    public void detailStatsAndLoaderList() throws Exception {
        Site site = new Site();
        CatalogClient c = client(null, site);
        assertEquals("github.com/x/noid", c.detail("x/noid", new Cancel()).id());
        try {
            c.detail("x/missing", new Cancel());
            fail("found");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_NOT_FOUND, e.code());
        }
        Map<String, Stats> stats = c.stats(new Cancel());
        assertFalse(stats.isEmpty());
        LoaderList loaders = c.loaderList(new Cancel());
        assertFalse(loaders.games().isEmpty());
        assertNotNull(loaders.versions(loaders.games().get(0)));
    }
}
