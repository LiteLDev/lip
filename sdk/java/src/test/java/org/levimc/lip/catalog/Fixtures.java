// Catalogue fixtures (port of upstream fixtures_test.go) under src/test/resources/catalog: files written for the
// tests, shaped like levimc.org/api/v5/mods/<id>/index.json, and in site/ real files of version 5 of the API,
// index.json and four files of mods, kept byte for byte as levimc.org served them on 2026-12-15 at 04:17 UTC
// (https://levimc.org/api/v5/mods/index.json and .../mods/<id>/index.json; the same files as sdk/go/catalog/testdata/
// and the same build as conformance/catalog/mods/). The real files of conformance/catalog/mods/ are read from there.
package org.levimc.lip.catalog;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import org.levimc.lip.Conformance;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

final class Fixtures {
    static final String HOLO = "holo.json";
    static final String SERVER_ONLY = "serveronly.json";
    static final String LSE = "lse.json";
    static final String MONEY = "money.json";
    static final String CRASH = "crash.json";
    static final String ANDROID = "android-platforms.json";

    private Fixtures() {
    }

    static String text(String name) {
        try (InputStream in = Fixtures.class.getClassLoader().getResourceAsStream("catalog/" + name)) {
            if (in == null) {
                throw new IllegalStateException("missing fixture " + name);
            }
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            int n;
            while ((n = in.read(buf)) > 0) {
                out.write(buf, 0, n);
            }
            return new String(out.toByteArray(), StandardCharsets.UTF_8);
        } catch (IOException e) {
            throw new IllegalStateException(e);
        }
    }

    static CatalogModels.Detail detail(String name) {
        return CatalogModels.Detail.parse(text(name));
    }

    static final String RID = "android-arm64";
    /** The platform every mod of the shared fixture has. */
    static final String WIN = "win-x64";

    static CatalogModels.Package pkg(String name) {
        return Catalog.Index.parsePackage(detail(name), RID);
    }

    /** fixtureIndex: LegacyMoney, LHolo, BackupHelper (server only), LSE and CrashLogger, for android-arm64. */
    static Catalog.Index index() {
        return Catalog.Index.build(new ArrayList<>(Arrays.asList(detail(MONEY), detail(HOLO), detail(SERVER_ONLY),
                detail(LSE), detail(CRASH))), RID);
    }

    /** fixtureDB: a loader list for the fixtures. */
    static LoaderDb db() {
        Map<String, List<String>> raw = new LinkedHashMap<>();
        raw.put("1.26.51.01", Arrays.asList("26.51.0", "26.51.1"));
        raw.put("1.26.60.05", Arrays.asList("26.60.0", "26.60.4", "26.60.5-rc.1"));
        return LoaderLists.of(raw);
    }

    // ---- the real files of conformance/catalog/mods/ --------------------------------

    /** The path below conformance/catalog/ of the file of LeviLamina. */
    static final String LEVILAMINA = "mods/github.com/LiteLDev/LeviLamina/index.json";

    /** A file of conformance/catalog/ ("mods/github.com/LiteLDev/LeviLamina/index.json"). */
    static String conformanceText(String path) {
        return Conformance.text("catalog/" + path);
    }

    /** A file of the catalogue of conformance/catalog/, by its path below it. */
    static CatalogModels.Detail conformanceDetail(String path) {
        return CatalogModels.Detail.parse(conformanceText(path));
    }

    // ---- the shared fixture (levimc.org's own test data) ------------------------

    /** A file of the shared fixture ("index.json", "github.com/LiteLDev/Arke/index.json"). */
    static String siteText(String path) {
        return text("site/" + path);
    }

    /** The detail of a mod of the shared fixture ("LiteLDev/Arke"). */
    static CatalogModels.Detail siteDetail(String ownerRepo) {
        return CatalogModels.Detail.parse(siteText("github.com/" + ownerRepo + "/index.json"));
    }

    /** The mods of the shared fixture's index.json, in its order. */
    static List<JsonObject> siteMods() {
        List<JsonObject> out = new ArrayList<>();
        for (JsonElement m : JsonParser.parseString(siteText("index.json")).getAsJsonObject().getAsJsonArray("mods")) {
            out.add(m.getAsJsonObject());
        }
        return out;
    }

    /**
     * The shared fixture's catalogue as a launcher lists it, to run the query on what the site's catalog-query.ts and
     * search.ts run on: each index entry whose side has "client" becomes a detail with its games and one version
     * whose default variant has a client entry per platform, depending on the entry's deps; parsed for its first
     * platform.
     */
    static List<CatalogModels.Package> siteCatalog() {
        // The popularity over the whole index, as the launcher's fetch attaches it.
        Map<String, Popularity.Stat> ranks = Catalog.Client.popularity(
                Catalog.GSON.fromJson(siteText("index.json"), Catalog.Client.IndexDoc.class));
        List<CatalogModels.Package> out = new ArrayList<>();
        for (JsonObject m : siteMods()) {
            boolean client = false;
            for (JsonElement side : m.getAsJsonArray("side")) client |= side.getAsString().equals("client");
            if (!client) continue;
            JsonObject d = new JsonObject();
            for (String k : new String[]{"id", "name", "description", "owner", "logo", "tags", "games", "kinds", "stars",
                    "license", "updated", "created"}) {
                if (m.has(k)) d.add(k, m.get(k));
            }
            JsonArray entries = new JsonArray();
            for (JsonElement p : m.getAsJsonArray("platform")) {
                JsonObject e = new JsonObject();
                e.addProperty("side", "client");
                e.add("platform", p);
                e.add("deps", m.get("deps"));
                entries.add(e);
            }
            JsonObject variants = new JsonObject();
            variants.add("", entries);
            JsonObject version = new JsonObject();
            version.addProperty("version", "1.0.0");
            version.add("variants", variants);
            JsonArray versions = new JsonArray();
            versions.add(version);
            d.add("versions", versions);
            CatalogModels.Detail detail = CatalogModels.Detail.parse(d.toString());
            Popularity.Stat rank = ranks.get(detail.id);
            detail.catalogPercentile = rank.percentile;
            detail.catalogHeat = rank.heat;
            String platform = m.getAsJsonArray("platform").get(0).getAsString();
            CatalogModels.Package p = Catalog.Index.parsePackage(detail, platform);
            if (p == null) throw new IllegalStateException(m.get("id") + " has no " + platform + " entry");
            out.add(p);
        }
        return out;
    }
}
