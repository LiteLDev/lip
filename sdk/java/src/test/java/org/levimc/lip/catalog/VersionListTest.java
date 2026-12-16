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

/** Version lists from levimc.org only (lip-sdk(3), "Version lists"). */
public class VersionListTest {
    private static List<String> fileVersions(String id) {
        List<String> out = new ArrayList<>();
        JsonObject d = Conformance.json("catalog/mods/" + id + "/index.json").getAsJsonObject();
        for (JsonElement v : d.getAsJsonArray("versions")) out.add(v.getAsJsonObject().get("version").getAsString());
        return out;
    }

    @Test
    public void leviLaminaVersionsComeOnlyFromLevimcOrg() throws Exception {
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
            assertEquals(LipException.ERR_PKG_VERSION_NOT_FOUND, e.code());
        }
        assertEquals(3, site.requests.size());
        for (String url : site.requests) {
            assertTrue(url, url.startsWith("https://levimc.org/api/v5/mods/github.com/LiteLDev/") && url.endsWith("/index.json"));
            assertFalse(url, url.contains("github.com/LiteLDev/LeviLamina.git") || url.contains("info/refs"));
        }
    }

    @Test
    public void versionSources() {
        assertEquals(Catalog.VersionSource.CATALOG, Catalog.versionSource("github.com/LiteLDev/LeviLamina"));
        assertEquals(Catalog.VersionSource.CATALOG, Catalog.versionSource("github.com/liteldev/mimalloc"));
        assertEquals(Catalog.VersionSource.GAME, Catalog.versionSource("github.com/LiteLDev/minecraft"));
        assertEquals(Catalog.VersionSource.GAME, Catalog.versionSource("github.com/LiteLDev/bds"));
        assertEquals(Catalog.VersionSource.GIT, Catalog.versionSource("github.com/GroupMountain/FuckNetherHeight"));
        assertEquals(Catalog.VersionSource.GIT, Catalog.versionSource("github.com/amatouhake/Lamium"));
        try {
            GameVersionsTest.catalog(new GameVersionsTest.Site()).versionList(new Cancel(), "github.com/amatouhake/Lamium");
            fail("Lamium is listed by the catalogue");
        } catch (IllegalArgumentException expected) {
            // its versions are its git tags
        } catch (LipException e) {
            fail(e.toString());
        }
    }

    /** conformance/catalog/versionlist.json, once the fixture is in the tree. */
    @Test
    public void conformance() throws Exception {
        if (!Conformance.file("catalog/versionlist.json").isFile()) return;
        GameVersionsTest.Site site = new GameVersionsTest.Site();
        Catalog c = GameVersionsTest.catalog(site);
        int n = 0;
        for (JsonElement e : Conformance.json("catalog/versionlist.json").getAsJsonObject().getAsJsonArray("cases")) {
            JsonObject k = e.getAsJsonObject();
            String what = k.get("description").getAsString(), id = k.get("id").getAsString();
            assertEquals(what, k.get("source").getAsString().toUpperCase(java.util.Locale.ROOT), Catalog.versionSource(id).name());
            if (Catalog.versionSource(id) != Catalog.VersionSource.CATALOG) continue;
            List<String> want = new ArrayList<>();
            for (JsonElement v : k.getAsJsonArray("versions")) want.add(v.getAsString());
            try {
                assertEquals(what, want, c.versionList(new Cancel(), id));
                assertTrue(what, k.get("error").isJsonNull());
            } catch (LipException x) {
                assertEquals(what, k.get("error").getAsString(), x.code());
            }
            assertEquals(what, k.get("url").getAsString(), site.requests.get(site.requests.size() - 1));
            n++;
        }
        assertTrue(n > 0);
    }
}
