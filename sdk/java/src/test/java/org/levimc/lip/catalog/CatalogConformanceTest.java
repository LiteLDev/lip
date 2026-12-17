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

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/** conformance/catalog: what every client of the catalogue derives from it (lip-catalog(7)). */
public class CatalogConformanceTest {
    @Test
    public void popularity() {
        List<Popularity.Entry> entries = new ArrayList<>();
        List<JsonObject> mods = new ArrayList<>();
        for (JsonElement e : Conformance.json("catalog/heat.json").getAsJsonObject().getAsJsonArray("mods")) {
            JsonObject m = e.getAsJsonObject();
            mods.add(m);
            entries.add(new Popularity.Entry(m.get("id").getAsString(), m.get("stars").getAsDouble(),
                    m.has("downloads") && !m.get("downloads").isJsonNull() ? m.get("downloads").getAsDouble() : 0));
        }
        Map<String, Popularity.Stat> stats = Popularity.compute(entries);
        assertFalse(mods.isEmpty());
        for (JsonObject m : mods) {
            String id = m.get("id").getAsString();
            Popularity.Stat st = stats.get(id);
            assertNotNull(id, st);
            assertEquals(id, m.get("k").getAsInt(), st.k);
            assertEquals(id, m.get("percentile").getAsDouble(), st.percentile, 0);
            assertEquals(id, m.get("heat").getAsLong(), st.heat);
        }
    }

    @Test
    public void theIndexLeavesOutEmptyAndRepeatedIds() {
        Catalog.Client.IndexDoc doc = Catalog.GSON.fromJson("{\"mods\": ["
                + "{\"id\": \"github.com/a/b\", \"side\": [\"server\"], \"platform\": [\"win-x64\"]},"
                + "{\"id\": \"GitHub.com/A/B\", \"side\": [\"client\"], \"platform\": [\"win-x64\"]},"
                + "{\"id\": \"\", \"side\": [\"client\"], \"platform\": [\"win-x64\"]},"
                + "{\"id\": \"github.com/c/d\", \"side\": [\"Client\"], \"platform\": [\"WIN-x64\"]}]}", Catalog.Client.IndexDoc.class);
        assertEquals(java.util.Collections.singletonList("github.com/c/d"),
                new ArrayList<>(Catalog.Client.clientPackages(doc, "win-x64").keySet()));
    }

    @Test
    public void popularityLeavesOutEmptyAndRepeatedIds() {
        List<Popularity.Entry> entries = new ArrayList<>();
        entries.add(new Popularity.Entry("github.com/a/b", 10, 10));
        entries.add(new Popularity.Entry("GitHub.com/A/B", 1000, 1000));
        entries.add(new Popularity.Entry("", 1000, 1000));
        entries.add(new Popularity.Entry("github.com/c/d", 1, 1));
        Map<String, Popularity.Stat> stats = Popularity.compute(entries);
        assertEquals(2, stats.size());
        assertEquals(0, stats.get("github.com/a/b").k);
        assertEquals(0.5, stats.get("github.com/c/d").percentile, 0);
    }

    /** A file of conformance/catalog/mods/, by its path relative to conformance/catalog/. */
    private static CatalogModels.Detail detail(String file) {
        return CatalogModels.Detail.parse(Conformance.text("catalog/" + file));
    }

    private static List<String> strings(JsonElement list) {
        List<String> out = new ArrayList<>();
        for (JsonElement e : list.getAsJsonArray()) out.add(e.getAsString());
        return out;
    }

    /**
     * The variants a version offers to a launcher on platform (lip-catalog(7), "Offered variants"), as the package of
     * the file for that platform has them: the variants with a file of the version available on platform, in the order
     * client, "", then the others by name.
     */
    private static List<String> offered(CatalogModels.Package p, String version, String platform) {
        List<String> out = new ArrayList<>();
        if (p == null) return out;
        for (CatalogModels.Variant v : p.variants) {
            CatalogModels.PackageFile f = v.findFile(version);
            if (f != null && f.availability(platform) == CatalogModels.Availability.AVAILABLE) out.add(v.key);
        }
        out.sort(Catalog.Index::compareVariantNames);
        return out;
    }

    @Test
    public void offeredVariants() {
        int versions = 0, firsts = 0;
        for (JsonElement e : Conformance.json("catalog/offered.json").getAsJsonObject().getAsJsonArray("mods")) {
            JsonObject m = e.getAsJsonObject();
            String what = m.get("description").getAsString();
            CatalogModels.Detail d = detail(m.get("file").getAsString());
            // The latest version by the rule of lip-catalog(7), "Versions and variants" (the first that is not a
            // prerelease, else the first), as the SDK computes it, not the file's own "latest".
            List<String> listed = new ArrayList<>();
            for (CatalogModels.Detail.Version v : CatalogModels.Detail.list(d.versions)) {
                if (v != null) listed.add(v.version);
            }
            assertEquals(what + ": latest", m.get("latestVersion").getAsString(),
                    CatalogModels.Versions.pickTargetVersion(listed));
            for (String platform : new String[]{"win-x64", "android-arm64"}) {
                CatalogModels.Package p = Catalog.Index.parsePackage(d, platform);
                String first = null;
                for (JsonElement x : m.getAsJsonArray("versions")) {
                    JsonObject v = x.getAsJsonObject();
                    String version = v.get("version").getAsString();
                    List<String> want = strings(v.getAsJsonObject("launcher").get(platform));
                    assertEquals(what + " " + version + " on " + platform, want, offered(p, version, platform));
                    if (first == null && !want.isEmpty()) first = want.get(0);
                    versions++;
                }
                // The versions of a file are listed newest first: a launcher offers first the first variant of the
                // newest version that offers any.
                if (first == null) {
                    assertNull(what + " on " + platform, p);
                } else {
                    assertEquals(what + ": offered first on " + platform, first, p.defaultVariant().key);
                    firsts++;
                }
            }
        }
        assertTrue(versions > 0);
        assertTrue(firsts > 0);
    }

    @Test
    public void installVariant() {
        int n = 0;
        for (JsonElement e : Conformance.json("catalog/installvariant.json").getAsJsonObject().getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            String what = c.get("description").getAsString() + " (" + c.get("file").getAsString() + " "
                    + c.get("version").getAsString() + " #" + c.get("variant").getAsString() + ")";
            LegacyVariants.Request r = LegacyVariants.installVariant(detail(c.get("file").getAsString()),
                    c.get("version").getAsString(), c.get("variant").getAsString());
            assertEquals(what, c.get("request").getAsString(), r.variant);
            assertEquals(what + ": fallback", c.get("fallback").getAsBoolean(), r.fallback);
            n++;
        }
        assertTrue(n > 0);
    }

    @Test
    public void loaderList() {
        JsonObject f = Conformance.json("catalog/loaderlist.json").getAsJsonObject();
        LoaderDb db = LoaderDb.fromDetail(detail(f.get("file").getAsString()));
        Map<String, List<String>> games = new LinkedHashMap<>();
        for (Map.Entry<String, JsonElement> g : f.getAsJsonObject("games").entrySet()) games.put(g.getKey(), strings(g.getValue()));
        assertEquals(new ArrayList<>(games.keySet()), new ArrayList<>(db.asMap().keySet()));
        assertEquals(games, db.asMap());
        int n = 0;
        for (JsonElement e : f.getAsJsonArray("lookups")) {
            JsonObject c = e.getAsJsonObject();
            String game = c.get("game").getAsString();
            assertEquals(c.get("description").getAsString() + " (" + game + ")", strings(c.get("versions")), db.versions(game));
            n++;
        }
        assertTrue(n > 0);
    }

    private static List<String> versions(List<ClientVersions.Version> list) {
        List<String> out = new ArrayList<>();
        for (ClientVersions.Version v : list) out.add(v.version + (v.preview ? " preview" : ""));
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
            List<ClientVersions.Version> got = ClientVersions.read(platform, Conformance.text(c.get("file").getAsString()));
            assertEquals(platform + " " + c.get("file").getAsString(), versions(c.get("versions")), versions(got));
            files++;
        }
        for (JsonElement e : f.getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            String platform = c.get("platform").getAsString();
            List<ClientVersions.Version> got = ClientVersions.read(platform, c.get("document"));
            assertEquals(c.get("description").getAsString() + " (" + platform + ")", versions(c.get("versions")), versions(got));
            cases++;
        }
        assertTrue(files >= 2);
        assertTrue(cases > 0);
    }
}
