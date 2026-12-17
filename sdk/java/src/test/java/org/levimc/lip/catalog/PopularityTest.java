package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNotNull;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.internal.catalog.CatalogWire;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Map;

public class PopularityTest {
    @Test
    public void testSharedFixture() {
        String json = Conformance.text("catalog/heat.json");
        Map<String, Stats> ranks = CatalogOps.computeStats(CatalogWire.GSON.fromJson(json, CatalogWire.IndexDoc.class));
        int n = 0;
        for (JsonElement e : JsonParser.parseString(json).getAsJsonObject().getAsJsonArray("mods")) {
            JsonObject m = e.getAsJsonObject();
            String id = m.get("id").getAsString();
            Stats s = ranks.get(id);
            assertNotNull(id, s);
            assertEquals(id + " percentile", m.get("percentile").getAsDouble(), s.percentile(), 0);
            assertEquals(id + " heat", m.get("heat").getAsLong(), s.heat());
            n++;
        }
        assertEquals(8, n);
    }

    @Test
    public void testSharedEdgeFixture() {
        int n = 0;
        for (JsonElement e : Conformance.json("catalog/heat-edge.json").getAsJsonObject().getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            String what = c.get("description").getAsString();
            JsonObject index = new JsonObject();
            index.add("mods", c.get("mods"));
            Map<String, Stats> ranks = CatalogOps.computeStats(CatalogWire.GSON.fromJson(index, CatalogWire.IndexDoc.class));
            List<String> left = new ArrayList<>();
            for (JsonElement r : c.getAsJsonArray("ranks")) left.add(r.getAsJsonObject().get("id").getAsString());
            assertEquals(what + ": the mods left in, in their order", left, new ArrayList<>(ranks.keySet()));
            for (JsonElement r : c.getAsJsonArray("ranks")) {
                JsonObject want = r.getAsJsonObject();
                String id = want.get("id").getAsString();
                Stats s = ranks.get(id);
                assertNotNull(what + ": '" + id + "'", s);
                assertEquals(what + ": '" + id + "' percentile", want.get("percentile").getAsDouble(), s.percentile(), 0);
                assertEquals(what + ": '" + id + "' heat", want.get("heat").getAsLong(), s.heat());
            }
            n++;
        }
        assertEquals(6, n);
    }

    @Test
    public void testCounts() {
        assertEquals(3, CatalogOps.count(3), 0);
        assertEquals(0, CatalogOps.count(2.5), 0);
        assertEquals(0, CatalogOps.count(-1), 0);
        assertEquals(0, CatalogOps.count(Double.NaN), 0);
        String[][] cases = {
                {"3", "3"}, {"3.0", "3"}, {"1e2", "100"}, {"0.1e1", "1"}, {"300E-2", "3"}, {"0", "0"}, {"-0", "0"},
                {"2.5", "0"}, {"-1", "0"}, {"-2.0", "0"}, {"1e-1", "0"}, {"2.0000000000000000001", "0"},
                {"\"9\"", "0"}, {"true", "0"}, {"null", "0"}, {"[1]", "0"}, {"{}", "0"},
        };
        for (String[] c : cases) {
            assertEquals(c[0], Double.parseDouble(c[1]), CatalogOps.count(JsonParser.parseString(c[0])), 0);
        }
        assertEquals("missing", 0, CatalogOps.count((JsonElement) null), 0);
    }

    @Test
    public void testPackageCounts() {
        Package p = CatalogOps.parsePackage(detail("x/a", 2.5, -3, "2026-01-01T00:00:00Z",
                "2025-01-01T00:00:00Z"), "client", "android-arm64");
        assertEquals(0L, p.stars());
        assertEquals(Long.valueOf(0L), p.downloads());
        p = CatalogOps.parsePackage(detail("x/a", 3.0, 1e2, "2026-01-01T00:00:00Z", "2025-01-01T00:00:00Z"),
                "client", "android-arm64");
        assertEquals(3L, p.stars());
        assertEquals(Long.valueOf(100L), p.downloads());
    }

    private static CatalogWire.DetailDoc detail(String id, double stars, double downloads, String updated, String created) {
        return CatalogWire.GSON.fromJson("{\"id\":\"" + id + "\",\"stars\":" + stars + ",\"downloads\":" + downloads
                + ",\"updated\":\"" + updated + "\",\"created\":\"" + created + "\",\"versions\":[{\"version\":\"1.0.0\","
                + "\"variants\":{\"\":[{\"side\":\"client\",\"platform\":\"android-arm64\"}]}}]}", CatalogWire.DetailDoc.class);
    }

    private static List<String> sorted(List<CatalogWire.DetailDoc> details, String sort) {
        List<Package> pkgs = CatalogOps.buildPackages(details, "client", "android-arm64");
        Query q = new Query(null, null, null, null, null, null, null, null, null, sort);
        List<String> out = new ArrayList<>();
        for (Package p : Catalog.search(pkgs, q)) out.add(p.identifier());
        return out;
    }

    @Test
    public void testSorts() {
        List<CatalogWire.DetailDoc> details = new ArrayList<>(Arrays.asList(
                detail("x/c", 1, 0, "2026-03-01T00:00:00Z", "2026-02-01T00:00:00Z"),
                detail("x/a", 10, 100, "2026-01-01T00:00:00Z", "2025-01-01T00:00:00Z"),
                detail("x/B", 10, 100, "2026-02-01T00:00:00Z", "2025-01-01T00:00:00Z")));
        assertEquals("popularity, then updated", Arrays.asList("x/B", "x/a", "x/c"), sorted(details, "popularity"));
        assertEquals("updated", Arrays.asList("x/c", "x/B", "x/a"), sorted(details, "updated"));
        assertEquals("newest, then popularity, then the lower-case id", Arrays.asList("x/c", "x/a", "x/B"),
                sorted(details, "newest"));
        assertEquals("relevance without a search: the index's order", Arrays.asList("x/c", "x/a", "x/B"),
                sorted(details, "relevance"));
    }

    @Test
    public void testPackageFields() {
        CatalogWire.DetailDoc d = detail("x/a", 3, 2500, "2026-01-01T00:00:00Z", "2025-01-01T00:00:00Z");
        Package alone = CatalogOps.parsePackage(d, "client", "android-arm64");
        assertEquals(Long.valueOf(2500L), alone.downloads());
        assertEquals("fetched on its own: unknown", -1L, alone.heat());
        assertEquals(1.0, alone.percentile(), 0);
        Package listed = CatalogOps.buildPackages(new ArrayList<>(Collections.singletonList(d)), "client", "android-arm64").get(0);
        assertEquals(0.0, listed.percentile(), 0);
        assertEquals(Math.round(Math.sqrt(4.0 * 2501)) - 1, listed.heat());
    }
}
