// The catalogue query against the shared levimc.org fixture (the shared
// contract's A3), the v5 index.json of the site: the expected values are what
// the site's own mods/src/lib/search.ts and catalog-query.ts give on the mods
// of that index.json whose side has "client" (computed with them, at
// liteldev.github.io 975ef48, on the file levimc.org served on 2026-12-15 at
// 04:17 UTC, with the game versions filter of a launcher: games.client, a mod
// without any not restricted; the site's default order
// spreads authors, so results in the relevance order without a search are
// compared as sets). Values marked "featured table" are what this SDK gives:
// they differ from the site's because the site's featured tags and license
// tables have changed since CatalogFacets copied them.
package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import org.junit.BeforeClass;
import org.junit.Test;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Map;

public class CatalogQueryTest {
    private static List<CatalogModels.Package> catalog;

    @BeforeClass
    public static void load() {
        catalog = Fixtures.siteCatalog();
    }

    private static String shortId(String id) {
        return id.replace("github.com/", "");
    }

    /** The first n results of a search as "owner/repo=score", by score then the catalogue's order. */
    private static List<String> search(String q, int n) {
        Map<String, Integer> scores = Catalog.Search.scores(catalog, q);
        List<CatalogModels.Package> hits = new ArrayList<>();
        for (CatalogModels.Package p : catalog) {
            if (scores.containsKey(p.identifier)) {
                hits.add(p);
            }
        }
        hits.sort((a, b) -> Integer.compare(scores.get(b.identifier), scores.get(a.identifier)));
        List<String> out = new ArrayList<>();
        for (CatalogModels.Package p : hits.subList(0, Math.min(n, hits.size()))) {
            out.add(shortId(p.identifier) + "=" + scores.get(p.identifier));
        }
        return out;
    }

    private static List<String> ids(List<CatalogModels.Package> pkgs, int n) {
        List<String> out = new ArrayList<>();
        for (CatalogModels.Package p : pkgs.subList(0, Math.min(n, pkgs.size()))) {
            out.add(shortId(p.identifier));
        }
        return out;
    }

    private static Catalog.Search.Query state() {
        return new Catalog.Search.Query();
    }

    private static CatalogModels.Package pkg(String id, String games) {
        return Catalog.Index.parsePackage(CatalogModels.Detail.parse("{\"id\":\"" + id + "\"" + games
                + ",\"versions\":[{\"version\":\"1.0.0\",\"format\":4,\"variants\":{\"\":[{\"side\":\"client\","
                + "\"platform\":\"" + Fixtures.RID + "\"}]}}]}"), Fixtures.RID);
    }

    @Test
    public void aPackageWithoutGameVersionsIsNotRestrictedToAny() {
        Catalog.Search.Query q = state();
        q.gv = Collections.singletonList("1.21.50");
        assertTrue(Catalog.Search.matchesFilters(pkg("github.com/a/any", ""), q));
        assertTrue("games of the server alone", Catalog.Search.matchesFilters(
                pkg("github.com/a/server", ",\"games\":{\"server\":[\"1.20.80\"]}"), q));
        assertTrue("gameVersions is not read", Catalog.Search.matchesFilters(
                pkg("github.com/a/old", ",\"gameVersions\":[\"1.20.80\"]"), q));
        assertTrue(Catalog.Search.matchesFilters(pkg("github.com/a/listed", ",\"games\":{\"client\":[\"1.21.50\"]}"), q));
        assertFalse(Catalog.Search.matchesFilters(pkg("github.com/a/other", ",\"games\":{\"client\":[\"1.20.80\"]}"), q));
    }

    @Test
    public void testSearchMatchesTheSite() {
        assertEquals("the mods of the index whose side has client", 189, catalog.size());
        assertEquals(Collections.singletonList("MiracleForest/GloamingForest=2"), search("land", 10));
        assertTrue("PLand runs on the server alone", search("领地", 10).isEmpty());
        assertEquals("featured names in every language", Arrays.asList("Nico6719/YEssential=6", "LiteLDev/LegacyMoney=6"),
                search("經濟", 10));
        assertEquals(Arrays.asList("Nico6719/YEssential=6", "LiteLDev/LegacyMoney=6"), search("economy", 10));
        assertEquals(Arrays.asList("Nico6719/YEssential=6", "LiteLDev/LegacyMoney=6"), search("经济", 10));
        assertEquals(53, Catalog.Search.scores(catalog, "lamina").size());
        assertEquals(Arrays.asList("amatouhake/LaminaPeek=11", "amatouhake/LaminaSort=11",
                "Long-Zixuan/SophisticatedBackpacks-LeviLamina-Release=3", "Long-Zixuan/EMC-LeviLamina-Release=3",
                "Long-Zixuan/Twilightforest-LeviLamina=2", "Long-Zixuan/Enchanted-Golden-Apple-Crafting-LeviLamina=2"),
                search("lamina", 6));
        assertEquals(Collections.singletonList("ZMBlocks/LL-TpOfflinePlayer=12"), search("teleport tp", 10));
        assertEquals(11, Catalog.Search.scores(catalog, "lse").size());
        assertEquals(Arrays.asList("ZMBlocks/LSE_Waila=21", "MiracleForest/iListenAttentively-LseExport=16",
                "MengHanLOVE1027/lse-easybackuper=15", "lgc-LLDev/FormAPIEx=9", "lgc-LLDev/NBSPlayer=6",
                "LiteLDev/LegacyRemoteCall=6"), search("lse", 6));
        assertEquals("an exact name scores highest", Arrays.asList("LiteLDev/LegacyScriptEngine=115",
                "ZMBlocks/LSE_Waila=6", "Nico6719/YEssential=6", "LiteLDev/LegacyRemoteCall=3",
                "MiracleForest/iListenAttentively-LseExport=3"), search("LegacyScriptEngine", 10));
        // Featured table: a featured tag's name ("Library / API") is searched.
        assertEquals(14, Catalog.Search.scores(catalog, "Library / API").size());
        assertEquals(Arrays.asList("sh-ayu/LeviCurios=27", "lgc-LLDev/FormAPIEx=23",
                "MiracleForest/iListenAttentively-Release=21", "LiteLDev/iListenAttentively=21",
                "LiteLDev/MoreDimensions=21", "LiteLDev/LegacyScriptEngine=18"), search("Library / API", 6));
        assertEquals("featured table", Arrays.asList("lgc-LLDev/FormAPIEx=29", "AFAlimru/Tessera=8"), search("api, form", 10));
        assertTrue("every word must match", Catalog.Search.scores(catalog, "lamina, 领地").isEmpty());
        assertNull("no query", Catalog.Search.scores(catalog, "  "));
    }

    @Test
    public void testOptionsMatchTheSite() {
        Catalog.Search.Options o = Catalog.Search.options(catalog);
        // Featured table: the site has 119 tags, its featured ones first.
        assertEquals(85, o.tags.size());
        assertEquals(Arrays.asList("library", "utility", "management", "game-mechanics", "adventure", "visual",
                "economy", "teleport", "anticheat", "optimization", "bugfix", "technology", "protocol", "lse", "immersive",
                "audio"), o.tags.subList(0, 16));
        assertEquals(5, o.licenses.size());
        assertEquals("permissive", o.licenses.get(0).family);
        assertEquals(Arrays.asList("MIT", "CC0-1.0", "Apache-2.0", "BSD-3-Clause"), o.licenses.get(0).ids);
        assertEquals("weak-copyleft", o.licenses.get(1).family);
        assertEquals(Arrays.asList("LGPL-3.0", "MPL-2.0"), o.licenses.get(1).ids);
        assertEquals("copyleft", o.licenses.get(2).family);
        assertEquals(Arrays.asList("GPL-3.0", "AGPL-3.0"), o.licenses.get(2).ids);
        assertEquals("other", o.licenses.get(3).family);
        // License table: the site lists CC-BY-NC-SA-4.0 here too.
        assertEquals(Collections.singletonList("NOASSERTION"), o.licenses.get(3).ids);
        assertEquals("none", o.licenses.get(4).family);
        assertTrue(o.licenses.get(4).ids.isEmpty());
        assertEquals(15, o.deps.size());
        assertEquals(Arrays.asList("github.com/LiteLDev/LeviLamina", "gitea.litebds.com/LiteLDev/legacy-script-engine-nodejs",
                "github.com/ch1-k-mc/JustEnoughItems-Bedrock", "github.com/LordBombardir/LLPlaceholderApi"),
                o.deps.subList(0, 4));
        assertEquals(79, o.authors.size());
        assertEquals(Arrays.asList("sh-ayu", "MiracleForest", "ch1-k-mc"), o.authors.subList(0, 3));
        assertEquals("the games of the client", Arrays.asList("1.26.60", "1.26.51", "1.26.40", "1.26.32", "1.26.20",
                "1.26.10", "1.21.132", "1.21.124"), o.gv);
    }

    @Test
    public void testFiltersAndSortsMatchTheSite() {
        Catalog.Search.Query s = state();
        s.licenses = Collections.singletonList("permissive");
        s.sort = Catalog.Search.SORT_POPULARITY;
        Catalog.Search.Result r = Catalog.Search.run(catalog, s);
        assertEquals(72, r.matched.size());
        assertEquals(Arrays.asList("QYCottage/BedrockTools", "LiteLDev/LegacyMoney", "AFAlimru/ModMenuBE"),
                ids(r.matched, 3));

        s = state();
        s.licenses = Collections.singletonList("other");
        assertEquals(8, Catalog.Search.run(catalog, s).matched.size());

        s = state();
        s.gv = Collections.singletonList("1.21.50");
        s.sort = Catalog.Search.SORT_POPULARITY;
        r = Catalog.Search.run(catalog, s);
        assertEquals("the mods without games of the client", 66, r.matched.size());
        assertEquals(Arrays.asList("GlacieTeam/Glacie", "QYCottage/BedrockTools", "MiracleForest/iListenAttentively-Release",
                "Nico6719/YEssential", "GlacieTeam/AntiXray", "HuHoBot/BDSAdapter", "MiracleForest/iListenAttentively-LseExport",
                "MengHanLOVE1027/lse-easybackuper", "ZMBlocks/LSE_Waila", "SurvivalApparatusCommunication/BedrockBugFixes"),
                ids(r.matched, 10));

        s = state();
        s.tags = new Catalog.Search.Facet(null, Arrays.asList("library", "utility", "management"));
        s.sort = Catalog.Search.SORT_UPDATED;
        r = Catalog.Search.run(catalog, s);
        assertEquals("featured table (the site: 112)", 106, r.matched.size());
        assertEquals(Arrays.asList("zhyion071/LegalBedrockCosmos-LL-ANDROID", "sh-ayu/ImmersiveHotbar", "sh-ayu/3DSkinLayers"),
                ids(r.matched, 3));

        s = state();
        s.deps = Collections.singletonList("gitea.litebds.com/liteldev/legacy-script-engine-nodejs");
        s.sort = Catalog.Search.SORT_NEWEST;
        r = Catalog.Search.run(catalog, s);
        assertEquals("dependencies match in any case", Arrays.asList("xianyubb/org_out", "xianyubb/Organization"),
                ids(r.matched, 10));

        s = state();
        s.authors = Arrays.asList("MiracleForest", "groupmountain");
        s.sort = Catalog.Search.SORT_POPULARITY;
        r = Catalog.Search.run(catalog, s);
        assertEquals(16, r.matched.size());
        assertEquals(Arrays.asList("MiracleForest/iListenAttentively-Release", "MiracleForest/iListenAttentively-LseExport",
                "ZMBlocks/LSE_Waila"), ids(r.matched, 3));

        s = state();
        s.text = "lse";
        s.tags = new Catalog.Search.Facet(null, Collections.singletonList("lse"));
        assertEquals("the search score orders relevance", Arrays.asList("LL-LSE-Lab/MelonRind",
                "LiteLDev/LegacyScriptEngine"), ids(Catalog.Search.run(catalog, s).matched, 10));
    }

    @Test
    public void testCountsMatchTheSite() {
        Catalog.Search.Query s = state();
        s.tags = new Catalog.Search.Facet(Collections.singletonList("library"), Collections.singletonList("management"));
        s.authors = Collections.singletonList("LiteLDev");
        Catalog.Search.Result r = Catalog.Search.run(catalog, s);
        assertEquals(new HashSet<>(Arrays.asList("LiteLDev/iListenAttentively", "LiteLDev/LegacyMoney",
                "LiteLDev/LegacyRemoteCall", "LiteLDev/LegacyScriptEngine", "LiteLDev/MoreDimensions")),
                new HashSet<>(ids(r.matched, 10)));
        assertEquals(5, (int) r.tagCounts.get("library"));
        assertEquals("an excluded tag counts as included instead", 0, (int) r.tagCounts.get("management"));
        assertEquals(1, (int) r.tagCounts.get("economy"));
        assertEquals(0, (int) r.tagCounts.get("utility"));
        assertEquals(1, (int) r.tagCounts.get("lse"));
        assertEquals(1, (int) r.tagCounts.get("plugin-engine"));
        assertEquals(1, (int) r.licenseCounts.get("permissive"));
        assertEquals(3, (int) r.licenseCounts.get("weak-copyleft"));
        assertEquals(1, (int) r.licenseCounts.get("copyleft"));
        assertEquals(0, (int) r.licenseCounts.get("none"));
        assertEquals(1, (int) r.licenseCounts.get("MIT"));
        assertEquals(3, (int) r.licenseCounts.get("LGPL-3.0"));
        assertEquals("an OR group's option replaces the group", 5, (int) r.authorCounts.get("LiteLDev"));
        assertFalse("no client mod of GroupMountain", r.authorCounts.containsKey("GroupMountain"));
        // Featured table: the site counts 1, iListenAttentively-Release; this SDK's "library" also has LSE_Waila.
        assertEquals(2, (int) r.authorCounts.get("MiracleForest"));
        assertEquals(5, (int) r.depCounts.get("github.com/LiteLDev/LeviLamina"));
        assertEquals(1, (int) r.depCounts.get("github.com/LiteLDev/iListenAttentively"));
        assertEquals(5, (int) r.gvCounts.get("1.26.60"));
        assertEquals(4, (int) r.gvCounts.get("1.26.51"));
        assertEquals(3, (int) r.gvCounts.get("1.21.124"));
        assertEquals("one included tag, one excluded tag and one author", 3, Catalog.Search.filterCount(s));
        assertEquals(0, Catalog.Search.filterCount(Catalog.Search.clearFilters(s)));
    }
}
