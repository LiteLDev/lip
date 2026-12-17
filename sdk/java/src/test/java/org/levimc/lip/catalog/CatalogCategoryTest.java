package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.Test;
import org.levimc.lip.internal.catalog.CatalogWire;

import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;

public class CatalogCategoryTest {
    private static CatalogWire.IndexDoc indexDoc(String json) {
        return CatalogWire.GSON.fromJson(json, CatalogWire.IndexDoc.class);
    }

    private static Package pkg(String json, Boolean listedModpack) {
        CatalogWire.DetailDoc d = CatalogWire.GSON.fromJson(json, CatalogWire.DetailDoc.class);
        d.catalogModpack = listedModpack;
        return CatalogOps.parsePackage(d, "client", Fixtures.RID);
    }

    private static String detail(String kinds) {
        return "{\"id\":\"github.com/a/p\"," + (kinds == null ? "" : "\"kinds\":" + kinds + ",") + "\"versions\":["
                + "{\"version\":\"2.0.0\",\"variants\":{\"\":[{\"side\":\"client\",\"platform\":\"android-arm64\",\"deps\":{\"@modpack\":\"*\"}}]}},"
                + "{\"version\":\"1.0.0\",\"variants\":{\"\":[{\"side\":\"client\",\"platform\":\"android-arm64\",\"deps\":{\"github.com/a/b\":\"1.*\"}}]}}]}";
    }

    @Test
    public void testIndexModpackFlag() {
        CatalogWire.IndexDoc doc = indexDoc("{\"mods\":["
                + "{\"id\":\"github.com/a/pack\",\"kinds\":[\"modpack\"],\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/mod\",\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/no\",\"kinds\":[\"mod\",\"addon\"],\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/str\",\"kinds\":\"modpack\",\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/case\",\"kinds\":[\"Modpack\"],\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/old\",\"modpack\":true,\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\" github.com/a/trim \",\"kinds\":[1,\"modpack\"],\"side\":[\"client\"],\"platform\":[\"android-arm64\"]}]}");
        assertEquals(new HashSet<>(Arrays.asList("github.com/a/pack", " github.com/a/trim ")), CatalogOps.modpacks(doc));
        assertTrue(CatalogOps.modpacks(null).isEmpty());
        assertTrue(CatalogOps.modpacks(indexDoc(Fixtures.siteText("index.json"))).isEmpty());
    }

    @Test
    public void testModpackFromTheDetail() {
        assertTrue("its kinds has modpack", Fixtures.pkg("modpack.json").modpack());
        assertFalse(Fixtures.pkg(Fixtures.MONEY).modpack());
        assertFalse(Fixtures.pkg(Fixtures.HOLO).modpack());
        assertTrue(pkg(detail("[\"modpack\"]"), null).modpack());
        assertFalse(pkg(detail(null), null).modpack());
        assertFalse(pkg(detail("[\"mod\"]"), null).modpack());
        assertFalse(pkg(detail("[\"Modpack\"]"), null).modpack());
        assertFalse(pkg(detail("[\"modpack\"]"), false).modpack());
        assertTrue(pkg(detail("[\"mod\"]"), true).modpack());
        assertTrue(pkg(detail(null), null).variants().get(0).versions().get(0).modpack());
        assertFalse(Fixtures.pkg("modpack.json").deps().containsKey("@modpack"));
    }

    @Test
    public void testCategoryFilter() {
        Package money = Fixtures.pkg(Fixtures.MONEY), holo = Fixtures.pkg(Fixtures.HOLO),
                pack = Fixtures.pkg("modpack.json");
        List<Package> all = Arrays.asList(money, holo, pack);
        assertEquals(Collections.singletonList("mod"), Catalog.categories(money));
        assertEquals(Collections.singletonList("modpack"), Catalog.categories(pack));

        assertEquals(3, Catalog.search(all, new Query(null, null, null, null, null, null, null, null, null, null)).size());
        assertEquals(Collections.singletonList(pack),
                Catalog.search(all, new Query(null, Collections.singletonList("modpack"), null, null, null, null, null, null, null, null)));
        assertEquals(3, Catalog.search(all, new Query(null, Arrays.asList("mod", "modpack"), null, null, null, null, null, null, null, null)).size());
    }

    @Test
    public void testLibraryKind() {
        assertEquals(Collections.singletonList("mod"), pkg(detail("[\"mod\"]"), false).kinds());
        assertEquals(Collections.singletonList("library"), pkg(detail("[\"library\"]"), false).kinds());
        String declared = "{\"id\":\"github.com/a/rt\",\"versions\":[{\"version\":\"1.0.0\",\"variants\":{\"\":[{\"side\":\"client\","
                + "\"platform\":\"android-arm64\",\"deps\":{\"@library\":\"*\"}}]}}]}";
        assertEquals(Arrays.asList("mod", "library"), pkg(declared, false).kinds());
        String implicit = detail("[\"mod\"]").replace("github.com/a/p", "github.com/LiteLDev/LeviLamina");
        assertEquals(Arrays.asList("mod", "library"), pkg(implicit, false).kinds());
        assertEquals(Collections.singletonList("modpack"), pkg(implicit.replace("[\"mod\"]", "[\"modpack\"]"), null).kinds());
    }
}
