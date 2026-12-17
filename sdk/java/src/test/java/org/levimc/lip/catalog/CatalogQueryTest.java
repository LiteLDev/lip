package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.BeforeClass;
import org.junit.Test;
import org.levimc.lip.internal.catalog.CatalogWire;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

public class CatalogQueryTest {
    private static List<Package> catalog;

    @BeforeClass
    public static void load() {
        catalog = Fixtures.siteCatalog();
    }

    private static String shortId(String id) {
        return id.replace("github.com/", "");
    }

    private static List<String> searchIds(String text, int n) {
        List<Package> hits = Catalog.search(catalog, new Query(text, null, null, null, null, null, null, null, null, "relevance"));
        List<String> out = new ArrayList<>();
        for (Package p : hits.subList(0, Math.min(n, hits.size()))) {
            out.add(shortId(p.identifier()));
        }
        return out;
    }

    private static Package pkg(String id, String games) {
        CatalogWire.DetailDoc doc = CatalogWire.GSON.fromJson("{\"id\":\"" + id + "\"" + games
                + ",\"versions\":[{\"version\":\"1.0.0\",\"format\":4,\"variants\":{\"\":[{\"side\":\"client\","
                + "\"platform\":\"" + Fixtures.RID + "\"}]}}]}", CatalogWire.DetailDoc.class);
        return CatalogOps.parsePackage(doc, "client", Fixtures.RID);
    }

    @Test
    public void aPackageWithoutGameVersionsIsNotRestrictedToAny() {
        Query q = new Query(null, null, Collections.singletonList("1.21.50"), null, null, null, null, null, null, null);
        assertEquals(1, Catalog.search(Collections.singletonList(pkg("github.com/a/any", "")), q).size());
        assertEquals(1, Catalog.search(Collections.singletonList(pkg("github.com/a/listed", ",\"games\":{\"client\":[\"1.21.50\"]}")), q).size());
        assertEquals(0, Catalog.search(Collections.singletonList(pkg("github.com/a/other", ",\"games\":{\"client\":[\"1.20.80\"]}")), q).size());
    }

    @Test
    public void testSearchAndFacets() {
        assertEquals("the mods of the index whose side has client", 189, catalog.size());
        assertEquals(Collections.singletonList("MiracleForest/GloamingForest"), searchIds("land", 10));
        assertTrue("PLand runs on the server alone", searchIds("领地", 10).isEmpty());
        assertEquals(Arrays.asList("Nico6719/YEssential", "LiteLDev/LegacyMoney"), searchIds("經濟", 10));
        assertEquals(Arrays.asList("Nico6719/YEssential", "LiteLDev/LegacyMoney"), searchIds("economy", 10));
        assertEquals(Arrays.asList("Nico6719/YEssential", "LiteLDev/LegacyMoney"), searchIds("经济", 10));
        assertEquals(Collections.singletonList("ZMBlocks/LL-TpOfflinePlayer"), searchIds("teleport tp", 10));
        assertEquals("LiteLDev/LegacyScriptEngine", searchIds("LegacyScriptEngine", 10).get(0));
        assertTrue(searchIds("lamina, 领地", 10).isEmpty());

        Facets f = Catalog.facets(catalog);
        assertFalse(f.category().isEmpty());
        assertFalse(f.tags().isEmpty());
        assertFalse(f.license().isEmpty());
        assertFalse(f.authors().isEmpty());
    }
}
