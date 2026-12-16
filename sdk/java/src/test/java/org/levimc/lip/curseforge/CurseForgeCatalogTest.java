package org.levimc.lip.curseforge;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertSame;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Test;
import org.levimc.lip.LipException;
import org.levimc.lip.catalog.Catalog;
import org.levimc.lip.engine.Cancel;

import java.io.IOException;
import java.util.Arrays;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.CopyOnWriteArrayList;

import okhttp3.Interceptor;
import okhttp3.MediaType;
import okhttp3.OkHttpClient;
import okhttp3.Protocol;
import okhttp3.Response;
import okhttp3.ResponseBody;

/** Browsing CurseForge (lip-tui(1), "CurseForge") against a fake API. */
public class CurseForgeCatalogTest {
    private static final String API = "https://api.curseforge.com/v1";

    private static final class Api implements Interceptor {
        final List<String> requests = new CopyOnWriteArrayList<>();
        final Map<String, String> bodies = new ConcurrentHashMap<>();

        @Override
        public Response intercept(Chain chain) throws IOException {
            String url = chain.request().url().toString();
            requests.add(url + " key=" + chain.request().header("x-api-key"));
            String body = bodies.get(url);
            return new Response.Builder().request(chain.request()).protocol(Protocol.HTTP_1_1)
                    .code(body == null ? 404 : 200).message(body == null ? "Not Found" : "OK")
                    .body(ResponseBody.create(body == null ? "" : body, MediaType.get("application/json"))).build();
        }
    }

    private static CurseForgeCatalog client(Api api, String key) {
        return new CurseForgeCatalog(new OkHttpClient.Builder().addInterceptor(api).build(), key);
    }

    private static String project(int id, int classId, String file, String game) {
        return "{\"id\": " + id + ", \"classId\": " + classId + ", \"name\": \"P" + id + "\", \"summary\": \"s\","
                + " \"downloadCount\": 12, \"dateModified\": \"2026-01-02T00:00:00Z\","
                + " \"authors\": [{\"name\": \"Ann\"}], \"categories\": [{\"slug\": \"utility\"}, {\"slug\": \"utility\"}],"
                + " \"links\": {\"websiteUrl\": \"https://www.curseforge.com/p\"},"
                + " \"latestFilesIndexes\": [{\"filename\": \"" + file + "\", \"gameVersion\": \"" + game + "\"},"
                + " {\"filename\": \"x.MCPACK\", \"gameVersion\": \"1.21.50\"}]}";
    }

    @Test
    public void readsTheFeedPageByPage() throws Exception {
        Api api = new Api();
        api.bodies.put(API + "/categories?gameId=78022&classesOnly=true",
                "{\"data\": [{\"id\": 1, \"slug\": \"addons\"}, {\"id\": 2, \"slug\": \"Worlds\"}, {\"id\": 3, \"slug\": \"skins\"}]}");
        StringBuilder page = new StringBuilder("{\"pagination\": {\"totalCount\": 60}, \"data\": [");
        for (int i = 1; i <= 50; i++) {
            if (i > 1) page.append(',');
            String p = project(100 + i, i == 2 ? 3 : 1, i == 3 ? "a.zip" : "a.mcaddon", "26.60");
            page.append(i == 3 ? p.replace("x.MCPACK", "x.zip") : p);
        }
        api.bodies.put(API + "/mods/search?gameId=78022&sortField=2&sortOrder=desc&index=0&pageSize=50&searchFilter=a%20b",
                page.append("]}").toString());
        api.bodies.put(API + "/mods/search?gameId=78022&sortField=2&sortOrder=desc&index=50&pageSize=50&searchFilter=a%20b",
                "{\"pagination\": {\"totalCount\": 60}, \"data\": [" + project(900, 2, "w.mcworld", "1.21") + "]}");
        CurseForgeCatalog cf = client(api, "k");
        assertTrue(cf.available());
        CurseForgeFeed feed = cf.feed(" a b ", Catalog.Search.SORT_RELEVANCE);
        assertSame(feed, cf.feed("a b", Catalog.Search.SORT_POPULARITY));
        assertEquals(CurseForgeListing.EMPTY.projects, feed.listing().projects);
        feed.readNext(new Cancel());
        CurseForgeListing l = feed.listing();
        // Of a class a server does not use, or without an installable file: not listed.
        assertEquals(48, l.projects.size());
        assertFalse(l.exhausted);
        CurseForgeProject p = l.projects.get(0);
        assertEquals("curseforge.com/101", p.id);
        assertEquals("P101", p.name);
        assertEquals("Ann", p.owner);
        assertEquals(Arrays.asList("utility"), p.tags);
        assertEquals(Arrays.asList("1.26.60", "1.21.50"), p.gameVersions);
        assertEquals(Long.valueOf(12), p.downloads);
        assertEquals("https://www.curseforge.com/p", p.url);
        feed.readNext(new Cancel());
        l = feed.listing();
        assertEquals(49, l.projects.size());
        assertEquals(Arrays.asList("1.21.50", "1.21.0"), l.projects.get(48).gameVersions);
        assertTrue(l.exhausted);
        int before = api.requests.size();
        feed.readNext(new Cancel());
        assertEquals(before, api.requests.size());
        for (String r : api.requests) assertTrue(r, r.startsWith(API + "/") && r.endsWith(" key=k"));
        // The classes are read once.
        assertEquals(1, api.requests.stream().filter(r -> r.contains("/categories")).count());
    }

    @Test
    public void sortsMapToFields() {
        CurseForgeCatalog cf = client(new Api(), "k");
        assertTrue(cf.feed("", Catalog.Search.SORT_UPDATED).pageUrl(0).contains("sortField=3&"));
        assertTrue(cf.feed("", Catalog.Search.SORT_NEWEST).pageUrl(50).contains("sortField=11&sortOrder=desc&index=50&pageSize=50"));
        assertFalse(cf.feed("", Catalog.Search.SORT_POPULARITY).pageUrl(0).contains("searchFilter"));
    }

    @Test
    public void withoutAKeyNothingIsSent() {
        Api api = new Api();
        CurseForgeCatalog cf = client(api, "");
        assertFalse(cf.available());
        try {
            cf.feed("", Catalog.Search.SORT_POPULARITY).readNext(new Cancel());
            fail("read without a key");
        } catch (LipException e) {
            assertEquals(LipException.ERR_PKG_INDEX_UNAVAILABLE, e.code());
        }
        assertTrue(api.requests.isEmpty());
    }

    @Test
    public void detail() throws Exception {
        Api api = new Api();
        api.bodies.put(API + "/mods/7", "{\"data\": {\"id\": 7, \"gameId\": 78022}}");
        StringBuilder files = new StringBuilder("{\"data\": [");
        for (int i = 0; i < 50; i++) {
            if (i > 0) files.append(',');
            files.append("{\"id\": ").append(1000 + i).append(", \"isAvailable\": ").append(i != 1)
                    .append(", \"downloadUrl\": \"https://x/").append(i).append("\", \"fileName\": \"f.mcpack\", \"releaseType\": ")
                    .append(i == 49 ? 2 : 1).append('}');
        }
        api.bodies.put(API + "/mods/7/files?index=0&pageSize=50", files.append("]}").toString());
        api.bodies.put(API + "/mods/7/files?index=50&pageSize=50",
                "{\"data\": [{\"id\": 5, \"isAvailable\": true, \"downloadUrl\": \"http://x\", \"fileName\": \"f.mcpack\", \"releaseType\": 1}]}");
        api.bodies.put(API + "/mods/7/description", "{\"data\": \"<p>Hello &amp; welcome</p><br><p></p><p></p><div>Two</div>\"}");
        CurseForgeCatalog cf = client(api, "k");
        CurseForgeDetail d = cf.detail(new Cancel(), "curseforge.com/7#x");
        assertEquals("curseforge.com/7", d.id);
        assertEquals(49, d.versions.size());
        assertEquals("1049.0.0-beta", d.versions.get(0));
        assertEquals("1048.0.0", d.latest);
        assertEquals("1000.0.0", d.versions.get(48));
        assertEquals("Hello & welcome\n\nTwo", d.readme);
        assertSame(d, cf.detail(new Cancel(), "curseforge.com/7"));
        try {
            cf.detail(new Cancel(), "github.com/a/b");
            fail();
        } catch (LipException e) {
            assertEquals(LipException.ERR_PKG_NOT_FOUND, e.code());
        }
    }

    @Test
    public void gameVersionsAndText() {
        assertEquals("1.26.60", CurseForgeCatalog.gameVersion("26.60"));
        assertEquals("1.26.62", CurseForgeCatalog.gameVersion("26.60.2".replace("60.2", "62")));
        assertEquals("1.21.0", CurseForgeCatalog.gameVersion("1.21"));
        assertEquals("1.21.50", CurseForgeCatalog.gameVersion("01.21.050"));
        assertNull(CurseForgeCatalog.gameVersion("Bedrock"));
        assertTrue(CurseForgeCatalog.isProject("curseforge.com/12#a"));
        assertFalse(CurseForgeCatalog.isProject("curseforge.com/012"));
    }
}
