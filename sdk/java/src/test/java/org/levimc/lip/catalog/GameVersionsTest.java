package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.engine.Cancel;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

import java.io.IOException;
import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.CopyOnWriteArrayList;

import okhttp3.Interceptor;
import okhttp3.MediaType;
import okhttp3.OkHttpClient;
import okhttp3.Protocol;
import okhttp3.Response;
import okhttp3.ResponseBody;

/** The lists of builds of the game, one rule for the server and the client (lip-sdk(3), "Game versions"). */
public class GameVersionsTest {
    /**
     * conformance/server/packages.json: the versions that the builds list names, highest first, with the build of each
     * variant ("" and "windows": server/win-x64; "linux": server/linux-x64).
     */
    @Test
    public void serverVersionsAgreeWithPackagesJson() {
        JsonObject f = Conformance.json("server/packages.json").getAsJsonObject();
        String list = Conformance.text(f.get("file").getAsString());
        Map<String, GameVersion> win = Versions.byVersion(Catalog.readGameVersions(Catalog.SIDE_SERVER, "win-x64", list));
        Map<String, GameVersion> linux = Versions.byVersion(Catalog.readGameVersions(Catalog.SIDE_SERVER, "linux-x64", list));
        List<String> want = new ArrayList<>();
        Map<String, String> windowsBuilds = new LinkedHashMap<>(), linuxBuilds = new LinkedHashMap<>();
        for (JsonElement e : f.getAsJsonArray("packages")) {
            JsonObject p = e.getAsJsonObject();
            String version = p.get("version").getAsString();
            want.add(version);
            JsonObject variants = p.getAsJsonObject("variants");
            if (variants.has("")) {
                assertEquals(version, variants.get("").getAsString(), variants.get("windows").getAsString());
                windowsBuilds.put(version, variants.get("windows").getAsString());
            }
            if (variants.has("linux")) linuxBuilds.put(version, variants.get("linux").getAsString());
        }
        assertTrue(want.size() > 100);
        List<String> got = new ArrayList<>(win.keySet());
        for (String v : linux.keySet()) if (!got.contains(v)) got.add(v);
        got.sort((a, b) -> -org.levimc.lip.engine.SemVer.compare(a, b));
        assertEquals(want, got);
        Map<String, String> gotWindows = new LinkedHashMap<>(), gotLinux = new LinkedHashMap<>();
        for (Map.Entry<String, GameVersion> e : win.entrySet()) gotWindows.put(e.getKey(), e.getValue().build());
        for (Map.Entry<String, GameVersion> e : linux.entrySet()) gotLinux.put(e.getKey(), e.getValue().build());
        assertEquals(windowsBuilds, gotWindows);
        assertEquals(linuxBuilds, gotLinux);
    }

    /** conformance/versions/game.json, "files", once the fixture is in the tree: both sides. */
    @Test
    public void gameJsonFiles() {
        if (!Conformance.file("versions/game.json").isFile()) return;
        int n = 0;
        for (JsonElement e : Conformance.json("versions/game.json").getAsJsonObject().getAsJsonArray("files")) {
            JsonObject f = e.getAsJsonObject();
            String side = f.get("side").getAsString(), platform = f.get("platform").getAsString();
            List<GameVersion> got = Catalog.readGameVersions(side, platform, Conformance.text(f.get("file").getAsString()));
            List<String> want = new ArrayList<>(), have = new ArrayList<>();
            for (JsonElement b : f.getAsJsonArray("builds")) {
                JsonObject o = b.getAsJsonObject();
                want.add(o.get("build").getAsString() + " " + o.get("preview").getAsBoolean() + " " + o.get("release").getAsString()
                        + " " + (o.get("patch").isJsonNull() ? null : o.get("patch").getAsString()));
            }
            for (GameVersion g : got) have.add(g.build() + " " + g.preview() + " " + g.release() + " " + g.patch());
            assertEquals(side + " " + platform, want, have);
            List<String> wantVersions = new ArrayList<>(), haveVersions = new ArrayList<>();
            for (JsonElement v : f.getAsJsonArray("versions")) {
                wantVersions.add(v.getAsJsonObject().get("version").getAsString() + " " + v.getAsJsonObject().get("build").getAsString());
            }
            for (Map.Entry<String, GameVersion> v : Versions.byVersion(got).entrySet()) haveVersions.add(v.getKey() + " " + v.getValue().build());
            assertEquals(side + " " + platform + ": versions", wantVersions, haveVersions);
            n++;
        }
        assertTrue(n >= 4);
    }

    /** Serves the files of levimc.org/api/v5/mc/ from conformance/, recording the URLs. */
    static final class Site implements Interceptor {
        final List<String> requests = new CopyOnWriteArrayList<>();

        @Override
        public Response intercept(Chain chain) throws IOException {
            String url = chain.request().url().toString();
            requests.add(url);
            String body = null;
            if (url.equals("https://levimc.org/api/v5/mc/bds/versions/index.json")) body = Conformance.text("server/bds-versions.json");
            else if (url.equals(ClientVersions.GDK_URL)) body = Conformance.text("mc/gdk-versions.json");
            else if (url.equals(ClientVersions.ANDROID_URL)) body = Conformance.text("mc/android-versions.json");
            else if (url.startsWith(Catalog.Client.DEFAULT_BASE_URL)) {
                String path = url.substring(Catalog.Client.DEFAULT_BASE_URL.length());
                java.io.File file = Conformance.file("catalog/mods/" + path);
                if (file.isFile()) body = Conformance.text("catalog/mods/" + path);
            }
            return new Response.Builder().request(chain.request()).protocol(Protocol.HTTP_1_1)
                    .code(body == null ? 404 : 200).message(body == null ? "Not Found" : "OK")
                    .body(ResponseBody.create(body == null ? "" : body, MediaType.get("application/json"))).build();
        }
    }

    static Catalog catalog(Site site) {
        return new Catalog(CatalogEnv.builder("android-arm64")
                .http(new OkHttpClient.Builder().addInterceptor(site).build()).logger((m, t) -> { }).build());
    }

    @Test
    public void gameVersionsReadTheListsOfLevimcOrg() throws Exception {
        Site site = new Site();
        Catalog c = catalog(site);
        List<GameVersion> server = c.gameVersions(Catalog.SIDE_SERVER, "win-x64", new Cancel());
        assertEquals("1.26.70.3", server.get(0).build());
        assertEquals("1.26.70-patch.3", server.get(0).patch());
        List<GameVersion> gdk = c.gameVersions(Catalog.SIDE_CLIENT, "win-x64", new Cancel());
        assertTrue(gdk.get(gdk.size() - 1).preview());
        List<GameVersion> android = c.gameVersions(Catalog.SIDE_CLIENT, "android-arm64", new Cancel());
        assertTrue(android.size() > 100);
        assertEquals(java.util.Arrays.asList("https://levimc.org/api/v5/mc/bds/versions/index.json", ClientVersions.GDK_URL,
                ClientVersions.ANDROID_URL), site.requests);
        // No list: nothing is asked for.
        assertEquals(Collections.emptyList(), c.gameVersions(Catalog.SIDE_SERVER, "android-arm64", new Cancel()));
        assertEquals(Collections.emptyList(), c.gameVersions("other", "win-x64", new Cancel()));
        assertEquals(3, site.requests.size());
    }
}
