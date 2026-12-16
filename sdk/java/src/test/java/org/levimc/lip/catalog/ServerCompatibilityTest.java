package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;

import java.util.ArrayList;
import java.util.List;

/** conformance/catalog/compat.json, and the variants offered to a server (conformance/catalog/offered.json, "lip"). */
public class ServerCompatibilityTest {
    private static String str(JsonElement e) {
        return e == null || e.isJsonNull() ? null : e.getAsString();
    }

    @Test
    public void compat() {
        int n = 0;
        for (JsonElement e : Conformance.json("catalog/compat.json").getAsJsonObject().getAsJsonArray("server")) {
            JsonObject c = e.getAsJsonObject();
            CatalogModels.Detail.Version v = Catalog.GSON.fromJson(c.get("version"), CatalogModels.Detail.Version.class);
            assertEquals(c.get("description").getAsString(), c.get("fits").getAsBoolean(),
                    ServerCompatibility.isCompatible(v, c.get("variant").getAsString(), str(c.get("game")), str(c.get("loader"))));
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
            CatalogModels.Detail d = CatalogModels.Detail.parse(Conformance.text("catalog/" + m.get("file").getAsString()));
            assertEquals(what + ": lipFirst", str(m.get("lipFirst")), ServerCompatibility.firstOffered(d));
            for (JsonElement x : m.getAsJsonArray("versions")) {
                JsonObject v = x.getAsJsonObject();
                CatalogModels.Detail.Version version = null;
                for (CatalogModels.Detail.Version dv : d.versions) if (v.get("version").getAsString().equals(dv.version)) version = dv;
                List<String> want = new ArrayList<>();
                for (JsonElement s : v.getAsJsonArray("lip")) want.add(s.getAsString());
                assertEquals(what + " " + v.get("version").getAsString(), want, ServerCompatibility.offeredVariants(version));
                n++;
            }
        }
        assertTrue(n > 0);
    }
}
