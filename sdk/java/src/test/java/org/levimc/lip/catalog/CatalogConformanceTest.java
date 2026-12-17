package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.internal.ClientVersionsCore;
import org.levimc.lip.internal.catalog.CatalogWire;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/** conformance/catalog: what every client of the catalogue derives from it (lip-catalog(7)). */
public class CatalogConformanceTest {
    @Test
    public void popularity() {
        String json = Conformance.text("catalog/heat.json");
        CatalogWire.IndexDoc doc = CatalogWire.GSON.fromJson(json, CatalogWire.IndexDoc.class);
        Map<String, Stats> stats = CatalogOps.computeStats(doc);
        List<JsonObject> mods = new ArrayList<>();
        for (JsonElement e : Conformance.json("catalog/heat.json").getAsJsonObject().getAsJsonArray("mods")) {
            mods.add(e.getAsJsonObject());
        }
        assertFalse(mods.isEmpty());
        for (JsonObject m : mods) {
            String id = m.get("id").getAsString();
            Stats st = stats.get(id);
            assertNotNull(id, st);
            assertEquals(id, m.get("percentile").getAsDouble(), st.percentile(), 0);
            assertEquals(id, m.get("heat").getAsLong(), st.heat());
        }
    }

    @Test
    public void theIndexLeavesOutEmptyAndRepeatedIds() {
        CatalogWire.IndexDoc doc = CatalogWire.GSON.fromJson("{\"mods\": ["
                + "{\"id\": \"github.com/a/b\", \"side\": [\"server\"], \"platform\": [\"win-x64\"]},"
                + "{\"id\": \"GitHub.com/A/B\", \"side\": [\"client\"], \"platform\": [\"win-x64\"]},"
                + "{\"id\": \"\", \"side\": [\"client\"], \"platform\": [\"win-x64\"]},"
                + "{\"id\": \"github.com/c/d\", \"side\": [\"Client\"], \"platform\": [\"WIN-x64\"]}]}", CatalogWire.IndexDoc.class);
        assertEquals(Collections.singletonList("github.com/c/d"),
                new ArrayList<>(CatalogOps.matchingMods(doc, "client", "win-x64").keySet()));
    }

    private static Detail detail(String file) {
        return CatalogOps.parseDetailJson(Conformance.text("catalog/" + file));
    }

    private static List<String> strings(JsonElement list) {
        List<String> out = new ArrayList<>();
        for (JsonElement e : list.getAsJsonArray()) out.add(e.getAsString());
        return out;
    }

    @Test
    public void offeredVariants() {
        int versions = 0;
        for (JsonElement e : Conformance.json("catalog/offered.json").getAsJsonObject().getAsJsonArray("mods")) {
            JsonObject m = e.getAsJsonObject();
            String what = m.get("description").getAsString();
            Detail d = detail(m.get("file").getAsString());
            for (String platform : new String[]{"win-x64", "android-arm64"}) {
                for (JsonElement x : m.getAsJsonArray("versions")) {
                    JsonObject v = x.getAsJsonObject();
                    String version = v.get("version").getAsString();
                    DetailVersion dv = null;
                    for (DetailVersion cand : d.versions()) {
                        if (version.equals(cand.version())) {
                            dv = cand;
                            break;
                        }
                    }
                    List<String> want = strings(v.getAsJsonObject("launcher").get(platform));
                    assertEquals(what + " " + version + " on " + platform, want,
                            Catalog.offeredVariants(dv, "client", platform));
                    versions++;
                }
            }
        }
        assertTrue(versions > 0);
    }

    @Test
    public void installVariant() {
        int n = 0;
        for (JsonElement e : Conformance.json("catalog/installvariant.json").getAsJsonObject().getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            String what = c.get("description").getAsString() + " (" + c.get("file").getAsString() + " "
                    + c.get("version").getAsString() + " #" + c.get("variant").getAsString() + ")";
            String r = Catalog.installVariant(detail(c.get("file").getAsString()),
                    c.get("version").getAsString(), c.get("variant").getAsString());
            assertEquals(what, c.get("request").getAsString(), r);
            n++;
        }
        assertTrue(n > 0);
    }

    @Test
    public void loaderList() {
        JsonObject f = Conformance.json("catalog/loaderlist.json").getAsJsonObject();
        LoaderList db = LoaderList.fromDetail(detail(f.get("file").getAsString()));
        Map<String, List<String>> games = new LinkedHashMap<>();
        for (Map.Entry<String, JsonElement> g : f.getAsJsonObject("games").entrySet()) games.put(g.getKey(), strings(g.getValue()));
        for (Map.Entry<String, List<String>> g : games.entrySet()) {
            assertEquals(g.getKey(), g.getValue(), db.versions(g.getKey()));
        }
        int n = 0;
        for (JsonElement e : f.getAsJsonArray("lookups")) {
            JsonObject c = e.getAsJsonObject();
            String game = c.get("game").getAsString();
            assertEquals(c.get("description").getAsString() + " (" + game + ")", strings(c.get("versions")), db.versions(game));
            n++;
        }
        assertTrue(n > 0);
    }

    private static List<String> versions(List<ClientVersionsCore.ClientVersionEntry> list) {
        List<String> out = new ArrayList<>();
        for (ClientVersionsCore.ClientVersionEntry v : list) out.add(v.version + (v.preview ? " preview" : ""));
        return out;
    }

    private static List<String> versions(JsonElement want) {
        List<String> out = new ArrayList<>();
        for (JsonElement e : want.getAsJsonArray()) {
            JsonObject v = e.getAsJsonObject();
            out.add(v.get("version").getAsString() + (v.get("preview").getAsBoolean() ? " preview" : ""));
        }
        return out;
    }

    @Test
    public void clientVersions() {
        JsonObject f = Conformance.json("mc/clientversions.json").getAsJsonObject();
        int files = 0, cases = 0;
        for (JsonElement e : f.getAsJsonArray("files")) {
            JsonObject c = e.getAsJsonObject();
            String platform = c.get("platform").getAsString();
            List<ClientVersionsCore.ClientVersionEntry> got = ClientVersionsCore.read(platform, Conformance.text(c.get("file").getAsString()));
            assertEquals(platform + " " + c.get("file").getAsString(), versions(c.get("versions")), versions(got));
            files++;
        }
        for (JsonElement e : f.getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            String platform = c.get("platform").getAsString();
            List<ClientVersionsCore.ClientVersionEntry> got = ClientVersionsCore.read(platform, c.get("document"));
            assertEquals(c.get("description").getAsString() + " (" + platform + ")", versions(c.get("versions")), versions(got));
            cases++;
        }
        assertTrue(files >= 2);
        assertTrue(cases > 0);
    }
}
