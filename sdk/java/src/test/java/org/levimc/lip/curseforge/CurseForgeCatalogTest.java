package org.levimc.lip.curseforge;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Test;
import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;
import org.levimc.lip.host.TestEnvironment;

import java.io.IOException;
import java.time.Instant;
import java.util.Arrays;
import java.util.Collections;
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

/** CurseForge module tests (lip-sdk(3), "curseforge"). */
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

    private static CurseForgeClient client(Api api, String key) {
        TestEnvironment env = new TestEnvironment("UTC", Collections.<String>emptyList())
                .transport(new OkHttpClient.Builder().addInterceptor(api).build());
        return CurseForge.open(key, new Host(null, null, null, null, env));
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
    public void browseReadsPagesAndFiltersByClassAndInstallable() throws Exception {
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

        CurseForgeClient cf = client(api, "k");
        assertEquals("k", cf.apiKey());
        CurseForgeFeed feed1 = cf.browse(" a b ", 2, 0, new Cancel());
        assertEquals(48, feed1.items().size());
        assertEquals(60L, feed1.total());
        CurseForgeProject p = feed1.items().get(0);
        assertEquals("curseforge.com/101", p.id());
        assertEquals("P101", p.name());
        assertEquals("Ann", p.owner());
        assertEquals(Arrays.asList("utility"), p.tags());
        assertEquals(Arrays.asList("1.26.60", "1.21.50"), p.gameVersions());
        assertEquals(Long.valueOf(12), p.downloads());
        assertEquals("https://www.curseforge.com/p", p.url());

        CurseForgeFeed feed2 = cf.browse("a b", 2, 50, new Cancel());
        assertEquals(1, feed2.items().size());
        assertEquals(51L, feed2.total());
        assertEquals(Arrays.asList("1.21.50", "1.21.0"), feed2.items().get(0).gameVersions());
        // Categories are cached
        assertEquals(1, api.requests.stream().filter(r -> r.contains("/categories")).count());
    }

    @Test
    public void withoutAKeyNothingIsSent() {
        Api api = new Api();
        CurseForgeClient cf = client(api, "");
        try {
            cf.browse("", 2, 0, new Cancel());
            fail("read without a key");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_INDEX_UNAVAILABLE, e.code());
        }
        assertTrue(api.requests.isEmpty());
    }

    @Test
    public void packagesListsInstallableFileVersionsHighestFirst() throws Exception {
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
        api.bodies.put(API + "/mods/8", "{\"data\": {\"id\": 8, \"gameId\": 432}}");

        CurseForgeClient cf = client(api, "k");
        List<String> versions = cf.packages(7, new Cancel());
        assertEquals(49, versions.size());
        assertEquals("1049.0.0-beta", versions.get(0));
        assertEquals("1048.0.0", versions.get(1));
        assertEquals("1000.0.0", versions.get(48));

        try {
            cf.packages(8, new Cancel());
            fail("non-Bedrock project must fail");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_NOT_FOUND, e.code());
        }
    }

    @Test
    public void fileVersionAndFileGroups() {
        assertEquals("100.0.0", CurseForge.fileVersion(100, 1));
        assertEquals("100.0.0-beta", CurseForge.fileVersion(100, 2));
        assertEquals("100.0.0-alpha", CurseForge.fileVersion(100, 3));

        Instant t0 = Instant.parse("2026-01-01T12:00:00Z");
        CurseForgeFile bp = new CurseForgeFile(10, "MyAddon_v1_BP.mcpack", 1, Collections.singletonList("1.21.50"), t0);
        CurseForgeFile rp = new CurseForgeFile(11, "MyAddon_v1_RP.mcpack", 1, Collections.singletonList("1.21.50"), t0.plusSeconds(300));
        CurseForgeFile solo = new CurseForgeFile(12, "Other.mcaddon", 1, Collections.singletonList("1.21.50"), t0);
        Map<Long, List<Long>> groups = CurseForge.fileGroups(Arrays.asList(bp, rp, solo));
        assertEquals(Arrays.asList(10L, 11L), groups.get(10L));
        assertEquals(Arrays.asList(10L, 11L), groups.get(11L));
        assertNull(groups.get(12L));

        assertEquals("1.26.60", CurseForgeClient.gameVersion("26.60"));
        assertEquals("1.21.0", CurseForgeClient.gameVersion("1.21"));
        assertNull(CurseForgeClient.gameVersion("Bedrock"));
    }
}
