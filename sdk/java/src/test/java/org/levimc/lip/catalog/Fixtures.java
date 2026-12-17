package org.levimc.lip.catalog;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import org.levimc.lip.Conformance;
import org.levimc.lip.internal.catalog.CatalogWire;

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
    static final String RID = "android-arm64";
    static final String WIN = "win-x64";
    static final String LEVILAMINA = "mods/github.com/LiteLDev/LeviLamina/index.json";

    private Fixtures() {
    }

    static String text(String name) {
        try (InputStream in = Fixtures.class.getClassLoader().getResourceAsStream("catalog/" + name)) {
            if (in == null) throw new IllegalStateException("missing fixture " + name);
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            int n;
            while ((n = in.read(buf)) > 0) out.write(buf, 0, n);
            return new String(out.toByteArray(), StandardCharsets.UTF_8);
        } catch (IOException e) {
            throw new IllegalStateException(e);
        }
    }

    static CatalogWire.DetailDoc detailDoc(String name) {
        CatalogWire.DetailDoc d = CatalogWire.GSON.fromJson(text(name), CatalogWire.DetailDoc.class);
        return d == null ? new CatalogWire.DetailDoc() : d;
    }

    static Detail detail(String name) {
        return CatalogOps.toDetail(detailDoc(name));
    }

    static Package pkg(String name) {
        return CatalogOps.parsePackage(detailDoc(name), "client", RID);
    }

    static List<Package> index() {
        return CatalogOps.buildPackages(new ArrayList<>(Arrays.asList(
                detailDoc(MONEY), detailDoc(HOLO), detailDoc(SERVER_ONLY), detailDoc(LSE), detailDoc(CRASH))), "client", RID);
    }

    static LoaderList db() {
        Map<String, List<String>> raw = new LinkedHashMap<>();
        raw.put("1.26.51.01", Arrays.asList("26.51.0", "26.51.1"));
        raw.put("1.26.60.05", Arrays.asList("26.60.0", "26.60.4", "26.60.5-rc.1"));
        return LoaderLists.of(raw);
    }

    static String conformanceText(String path) {
        return Conformance.text("catalog/" + path);
    }

    static Detail conformanceDetail(String path) {
        return CatalogOps.parseDetailJson(conformanceText(path));
    }

    static String siteText(String path) {
        return text("site/" + path);
    }

    static Detail siteDetail(String ownerRepo) {
        return CatalogOps.parseDetailJson(siteText("github.com/" + ownerRepo + "/index.json"));
    }

    static List<JsonObject> siteMods() {
        List<JsonObject> out = new ArrayList<>();
        for (JsonElement m : JsonParser.parseString(siteText("index.json")).getAsJsonObject().getAsJsonArray("mods")) {
            out.add(m.getAsJsonObject());
        }
        return out;
    }

    static List<Package> siteCatalog() {
        Map<String, Stats> ranks = CatalogOps.computeStats(
                CatalogWire.GSON.fromJson(siteText("index.json"), CatalogWire.IndexDoc.class));
        List<Package> out = new ArrayList<>();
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
            CatalogWire.DetailDoc doc = CatalogWire.GSON.fromJson(d, CatalogWire.DetailDoc.class);
            Stats rank = ranks.get(doc.id);
            if (rank != null) {
                doc.catalogPercentile = rank.percentile();
                doc.catalogHeat = rank.heat();
            }
            String platform = m.getAsJsonArray("platform").get(0).getAsString();
            Package p = CatalogOps.parsePackage(doc, "client", platform);
            if (p == null) throw new IllegalStateException(m.get("id") + " has no " + platform + " entry");
            out.add(p);
        }
        return out;
    }
}
