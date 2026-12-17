package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Cancel;
import org.levimc.lip.Conformance;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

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
        CatalogClient c = GameVersionsTest.client(site);
        List<String> got = c.versionList("github.com/LiteLDev/LeviLamina", new Cancel());
        assertEquals(fileVersions("github.com/LiteLDev/LeviLamina"), got);
        assertTrue(got.contains("1.8.0-rc.1"));
        assertEquals(fileVersions("github.com/LiteLDev/mimalloc"), c.versionList("github.com/LiteLDev/mimalloc", new Cancel()));
        try {
            c.versionList("github.com/LiteLDev/NoSuchMod", new Cancel());
            fail("NoSuchMod has versions");
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_NOT_FOUND, e.code());
        }
        assertEquals(3, site.requests.size());
        for (String url : site.requests) {
            assertTrue(url, url.startsWith("https://levimc.org/api/v5/mods/github.com/LiteLDev/") && url.endsWith("/index.json"));
            assertFalse(url, url.contains(".git") || url.contains("info/refs"));
        }
    }

    @Test
    public void conformance() throws Exception {
        if (!Conformance.file("catalog/versionlist.json").isFile()) return;
        GameVersionsTest.Site site = new GameVersionsTest.Site();
        CatalogClient c = GameVersionsTest.client(site);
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
                assertEquals(what, want, c.versionList(id, new Cancel()));
                assertTrue(what, error == null || error.isJsonNull());
            } catch (LipException x) {
                assertTrue(what + ": " + x, error != null && !error.isJsonNull());
                if (error.isJsonPrimitive()) assertEquals(what, error.getAsString(), x.code());
            }
            n++;
        }
        assertTrue(n > 0);
    }
}
