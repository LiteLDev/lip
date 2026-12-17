package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.internal.catalog.CatalogWire;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/** conformance/catalog/compat.json, and the variants offered to a server (conformance/catalog/offered.json, "lip"). */
public class ServerCompatibilityTest {
    private static String str(JsonElement e) {
        return e == null || e.isJsonNull() ? null : e.getAsString();
    }

    private static GameVersion parseGameOrVersion(String s) {
        if (s == null) return null;
        GameVersion g = Versions.parseGame(s);
        if (g != null) return g;
        java.util.regex.Matcher m = java.util.regex.Pattern.compile("([0-9]+\\.[0-9]+\\.[0-9]+)-patch\\.([0-9]+)").matcher(s);
        return m.matches() ? Versions.parseGame(m.group(1) + "." + m.group(2)) : null;
    }

    private static DetailVersion toDetailVersion(CatalogWire.VersionDoc v) {
        Map<String, List<Entry>> vars = null;
        if (v.variants != null) {
            vars = new LinkedHashMap<>();
            for (Map.Entry<String, List<CatalogWire.EntryDoc>> ve : v.variants.entrySet()) {
                List<Entry> es = new ArrayList<>();
                for (CatalogWire.EntryDoc ed : CatalogWire.list(ve.getValue())) {
                    if (ed != null) es.add(new Entry(ed.side, ed.platform, ed.deps));
                }
                vars.put(ve.getKey(), es);
            }
        }
        Games g = v.games == null ? null : new Games(v.games.server, v.games.client);
        return new DetailVersion(v.version, v.format, v.released, vars, g,
                v.builds == null ? Collections.<String>emptyList() : CatalogWire.list(v.builds.client));
    }

    @Test
    public void compat() {
        int n = 0;
        for (JsonElement e : Conformance.json("catalog/compat.json").getAsJsonObject().getAsJsonArray("server")) {
            JsonObject c = e.getAsJsonObject();
            CatalogWire.VersionDoc vd = CatalogWire.GSON.fromJson(c.get("version"), CatalogWire.VersionDoc.class);
            DetailVersion v = toDetailVersion(vd);
            assertEquals(c.get("description").getAsString(), c.get("fits").getAsBoolean(),
                    Catalog.fits(v, c.get("variant").getAsString(), parseGameOrVersion(str(c.get("game"))), str(c.get("loader"))));
            n++;
        }
        assertTrue(n > 0);
    }

    @Test
    public void offeredToLip() {
        int n = 0;
        for (JsonElement e : Conformance.json("catalog/offered.json").getAsJsonObject().getAsJsonArray("mods")) {
            JsonObject m = e.getAsJsonObject();
            String what = m.get("description").getAsString();
            Detail d = CatalogOps.parseDetailJson(Conformance.text("catalog/" + m.get("file").getAsString()));
            for (JsonElement x : m.getAsJsonArray("versions")) {
                JsonObject v = x.getAsJsonObject();
                DetailVersion version = null;
                for (DetailVersion dv : d.versions()) if (v.get("version").getAsString().equals(dv.version())) version = dv;
                List<String> want = new ArrayList<>();
                for (JsonElement s : v.getAsJsonArray("lip")) want.add(s.getAsString());
                assertEquals(what + " " + v.get("version").getAsString(), want, Catalog.offeredVariants(version, "server", null));
                n++;
            }
        }
        assertTrue(n > 0);
    }
}
