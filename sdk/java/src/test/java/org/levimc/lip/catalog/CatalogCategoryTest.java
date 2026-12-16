// The Category filter (levimc.org's catalog-query.ts "category"): a mod is a
// modpack when its kinds has "modpack" (lip-catalog(7), "Members"), as the
// catalogue index lists it, else as its file has it.
package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;

public class CatalogCategoryTest {
    private static Catalog.Client.IndexDoc indexDoc(String json) {
        return Catalog.GSON.fromJson(json, Catalog.Client.IndexDoc.class);
    }

    private static CatalogModels.Package pkg(String json, Boolean listedModpack) {
        CatalogModels.Detail d = CatalogModels.Detail.parse(json);
        d.catalogModpack = listedModpack;
        return Catalog.Index.parsePackage(d, Fixtures.RID);
    }

    private static String detail(String kinds) {
        return "{\"id\":\"github.com/a/p\"," + (kinds == null ? "" : "\"kinds\":" + kinds + ",") + "\"versions\":["
                + "{\"version\":\"2.0.0\",\"variants\":{\"\":[{\"side\":\"client\",\"platform\":\"android-arm64\",\"deps\":{\"@modpack\":\"*\"}}]}},"
                + "{\"version\":\"1.0.0\",\"variants\":{\"\":[{\"side\":\"client\",\"platform\":\"android-arm64\",\"deps\":{\"github.com/a/b\":\"1.*\"}}]}}]}";
    }

    @Test
    public void testIndexModpackFlag() {
        Catalog.Client.IndexDoc doc = indexDoc("{\"mods\":["
                + "{\"id\":\"github.com/a/pack\",\"kinds\":[\"modpack\"],\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/mod\",\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/no\",\"kinds\":[\"mod\",\"addon\"],\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/str\",\"kinds\":\"modpack\",\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/case\",\"kinds\":[\"Modpack\"],\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\"github.com/a/old\",\"modpack\":true,\"side\":[\"client\"],\"platform\":[\"android-arm64\"]},"
                + "{\"id\":\" github.com/a/trim \",\"kinds\":[1,\"modpack\"],\"side\":[\"client\"],\"platform\":[\"android-arm64\"]}]}");
        // Ids are read as given, white space included (lip-catalog(7), "Members"); "modpack" is no longer read.
        assertEquals(new HashSet<>(Arrays.asList("github.com/a/pack", " github.com/a/trim ")), Catalog.Client.modpacks(doc));
        assertTrue(Catalog.Client.modpacks(null).isEmpty());
        // The shared fixture has no modpack.
        assertTrue(Catalog.Client.modpacks(indexDoc(Fixtures.siteText("index.json"))).isEmpty());
    }

    @Test
    public void testModpackFromTheDetail() {
        assertTrue("its kinds has modpack", Fixtures.pkg("modpack.json").modpack);
        assertFalse(Fixtures.pkg(Fixtures.MONEY).modpack);
        assertFalse(Fixtures.pkg(Fixtures.HOLO).modpack);
        assertTrue(pkg(detail("[\"modpack\"]"), null).modpack);
        assertFalse("kinds alone says it: not the @modpack of the latest version", pkg(detail(null), null).modpack);
        assertFalse(pkg(detail("[\"mod\"]"), null).modpack);
        assertFalse("compared exactly", pkg(detail("[\"Modpack\"]"), null).modpack);
        // The index's kinds win when the index listed the package.
        assertFalse(pkg(detail("[\"modpack\"]"), false).modpack);
        assertTrue(pkg(detail("[\"mod\"]"), true).modpack);
        // The version itself is still that of a modpack, for setting up an instance.
        assertTrue(pkg(detail(null), null).defaultVariant().findFile("2.0.0").modpack);
        // The latest dependencies leave the fake dependency out.
        assertFalse(Fixtures.pkg("modpack.json").deps.containsKey("@modpack"));
    }

    @Test
    public void testCategoryFilterAndCounts() {
        CatalogModels.Package money = Fixtures.pkg(Fixtures.MONEY), holo = Fixtures.pkg(Fixtures.HOLO),
                pack = Fixtures.pkg("modpack.json");
        List<CatalogModels.Package> all = Arrays.asList(money, holo, pack);
        assertEquals(Catalog.Search.CATEGORY_MOD, Catalog.Search.category(money));
        assertEquals(Catalog.Search.CATEGORY_MODPACK, Catalog.Search.category(pack));

        Catalog.Search.Query q = new Catalog.Search.Query();
        Catalog.Search.Result r = Catalog.Search.run(all, q);
        assertEquals("none selected is all", 3, r.matched.size());
        assertEquals(Arrays.asList("mod", "modpack"), r.options.categories);
        assertEquals(Integer.valueOf(2), r.categoryCounts.get("mod"));
        assertEquals(Integer.valueOf(1), r.categoryCounts.get("modpack"));

        q.categories = Collections.singletonList("modpack");
        r = Catalog.Search.run(all, q);
        assertEquals(Collections.singletonList(pack), r.matched);
        assertEquals("an OR group: each option counted as the only value", Integer.valueOf(2), r.categoryCounts.get("mod"));
        assertEquals(Integer.valueOf(1), r.categoryCounts.get("modpack"));
        assertEquals(1, Catalog.Search.filterCount(q));

        q.categories = Arrays.asList("mod", "modpack");
        assertEquals("any of them", 3, Catalog.Search.run(all, q).matched.size());

        q.categories = Collections.singletonList("mod");
        q.authors = Collections.singletonList("example");
        r = Catalog.Search.run(all, q);
        assertTrue(r.matched.isEmpty());
        assertEquals("the other groups apply to the counts", Integer.valueOf(0), r.categoryCounts.get("mod"));
        assertEquals(Integer.valueOf(1), r.categoryCounts.get("modpack"));
        assertEquals("the category applies to the other counts", Integer.valueOf(0), r.authorCounts.get("example"));

        Catalog.Search.Query cleared = Catalog.Search.clearFilters(q);
        assertTrue(cleared.categories.isEmpty());
        assertEquals(Collections.singletonList("mod"), q.copy().categories);
    }

    /** "library" in kinds: from the catalogue, from @library = "*" in the latest version, or implicit for an id. */
    @Test
    public void testLibraryKind() {
        assertEquals(Arrays.asList("mod"), pkg(detail("[\"mod\"]"), false).kinds);
        assertEquals(Arrays.asList("library"), pkg(detail("[\"library\"]"), false).kinds);
        String declared = "{\"id\":\"github.com/a/rt\",\"versions\":[{\"version\":\"1.0.0\",\"variants\":{\"\":[{\"side\":\"client\","
                + "\"platform\":\"android-arm64\",\"deps\":{\"@library\":\"*\"}}]}}]}";
        assertEquals(Arrays.asList("mod", "library"), pkg(declared, false).kinds);
        String implicit = detail("[\"mod\"]").replace("github.com/a/p", "github.com/LiteLDev/LeviLamina");
        assertEquals(Arrays.asList("mod", "library"), pkg(implicit, false).kinds);
        // A modpack is a modpack alone.
        assertEquals(Arrays.asList("modpack"), pkg(implicit.replace("[\"mod\"]", "[\"modpack\"]"), null).kinds);
    }
}
