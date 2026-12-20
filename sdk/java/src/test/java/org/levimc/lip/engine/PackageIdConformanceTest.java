package org.levimc.lip.engine;

import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;

/** tests/sdk/conformance/package-id/cases.json: package ids (lip-package(7), "Package ids"). */
public class PackageIdConformanceTest {
    private static JsonObject cases() {
        return Conformance.json("package-id/cases.json").getAsJsonObject();
    }

    @Test
    public void acceptsTheValidIds() {
        int n = 0;
        for (JsonElement e : cases().getAsJsonArray("valid")) {
            String id = e.getAsString();
            assertNull(id, Source.checkModulePath(id));
            n++;
        }
        assertTrue(n > 0);
    }

    @Test
    public void rejectsTheInvalidIds() {
        int n = 0;
        for (JsonElement e : cases().getAsJsonArray("invalid")) {
            String id = e.getAsString();
            assertNotNull(id, Source.checkModulePath(id));
            n++;
        }
        assertTrue(n > 0);
    }
}
