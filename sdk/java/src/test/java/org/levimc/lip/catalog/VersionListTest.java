package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.LipException;
import org.levimc.lip.engine.Cancel;

import java.util.ArrayList;
import java.util.List;

/** The versions that the catalogue lists (lip-sdk(3), "Version lists"): a read of the catalogue, for interfaces. */
public class VersionListTest {
    private static List<String> fileVersions(String id) {
        List<String> out = new ArrayList<>();
        JsonObject d = Conformance.json("catalog/mods/" + id + "/index.json").getAsJsonObject();
        for (JsonElement v : d.getAsJsonArray("versions")) out.add(v.getAsJsonObject().get("version").getAsString());
        return out;
    }

    @Test
    public void listsTheVersionsOfTheCatalogueFile() throws Exception {
        GameVersionsTest.Site site = new GameVersionsTest.Site();
        Catalog c = GameVersionsTest.catalog(site);
        List<String> got = c.versionList(new Cancel(), "github.com/LiteLDev/LeviLamina");
        assertEquals(fileVersions("github.com/LiteLDev/LeviLamina"), got);
        assertTrue(got.contains("1.8.0-rc.1"));
        assertEquals(fileVersions("github.com/LiteLDev/mimalloc"), c.versionList(new Cancel(), "github.com/LiteLDev/mimalloc"));
        try {
            c.versionList(new Cancel(), "github.com/LiteLDev/NoSuchMod");
            fail("NoSuchMod has versions");
        } catch (LipException e) {
            assertEquals(LipException.ERR_PKG_NOT_FOUND, e.code());
        }
        // Only the files of the catalogue are read: never a repository.
        assertEquals(3, site.requests.size());
        for (String url : site.requests) {
            assertTrue(url, url.startsWith("https://levimc.org/api/v5/mods/github.com/LiteLDev/") && url.endsWith("/index.json"));
            assertFalse(url, url.contains(".git") || url.contains("info/refs"));
        }
    }

    @Test
    public void versionSources() {
        // Every package but the game is resolved from its source, LiteLDev's included.
        assertEquals(Catalog.VersionSource.GIT, Catalog.versionSource("github.com/LiteLDev/LeviLamina"));
        assertEquals(Catalog.VersionSource.GIT, Catalog.versionSource("github.com/liteldev/mimalloc"));
        assertEquals(Catalog.VersionSource.GAME, Catalog.versionSource("github.com/LiteLDev/minecraft"));
        assertEquals(Catalog.VersionSource.GAME, Catalog.versionSource("github.com/LiteLDev/bds"));
        assertEquals(Catalog.VersionSource.GIT, Catalog.versionSource("github.com/GroupMountain/FuckNetherHeight"));
        assertEquals(Catalog.VersionSource.GIT, Catalog.versionSource("github.com/amatouhake/Lamium"));
    }

    /** conformance/catalog/versionlist.json, once the fixture is in the tree: ids with the versions the catalogue lists. */
    @Test
    public void conformance() throws Exception {
        if (!Conformance.file("catalog/versionlist.json").isFile()) return;
        GameVersionsTest.Site site = new GameVersionsTest.Site();
        Catalog c = GameVersionsTest.catalog(site);
        int n = 0;
        for (JsonElement e : Conformance.json("catalog/versionlist.json").getAsJsonObject().getAsJsonArray("cases")) {
            JsonObject k = e.getAsJsonObject();
            String what = k.get("description").getAsString(), id = k.get("id").getAsString();
            JsonElement versions = k.get("versions");
            if (versions == null || !versions.isJsonArray()) continue;
            List<String> want = new ArrayList<>();
            for (JsonElement v : versions.getAsJsonArray()) want.add(v.getAsString());
            JsonElement error = k.get("error");
            try {
                assertEquals(what, want, c.versionList(new Cancel(), id));
                assertTrue(what, error == null || error.isJsonNull());
            } catch (LipException x) {
                assertTrue(what + ": " + x, error != null && !error.isJsonNull());
                if (error.isJsonPrimitive()) assertEquals(what, error.getAsString(), x.code());
            }
            JsonElement url = k.get("url");
            if (url != null && url.isJsonPrimitive()) {
                assertEquals(what, url.getAsString(), site.requests.get(site.requests.size() - 1));
            }
            n++;
        }
        assertTrue(n > 0);
    }
}
