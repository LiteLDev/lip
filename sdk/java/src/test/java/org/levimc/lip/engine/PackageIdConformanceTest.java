package org.levimc.lip.engine;

import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.ids.Ids;

/** tests/sdk/conformance/package-id/cases.json: package ids (lip-package(7), "Package ids"). */
public class PackageIdConformanceTest {
    private static JsonObject cases() {
        return Conformance.json("package-id/cases.json").getAsJsonObject();
    }

    @Test
    public void acceptsTheValidIds() {
        int n = 0;
        // REQ-PKG-001, INV-SDK-001: validate the shared cases through the public SDK.
        for (JsonElement e : cases().getAsJsonArray("valid")) {
            String id = e.getAsString();
            assertTrue(id, Ids.isValidId(id));
            n++;
        }
        assertTrue(n > 0);
    }

    @Test
    public void rejectsTheInvalidIds() {
        int n = 0;
        // REQ-PKG-001, INV-SDK-001: Java reports rejection as false.
        for (JsonElement e : cases().getAsJsonArray("invalid")) {
            String id = e.getAsString();
            assertFalse(id, Ids.isValidId(id));
            n++;
        }
        assertTrue(n > 0);
    }

    @Test
    public void rejectsDecoratedPackageIds() {
        // REQ-PKG-001: a package id is not trimmed or parsed as a URL.
        String id = "github.com/LiteLDev/LeviOptimize";
        assertTrue(Ids.isValidId(id));
        assertFalse(Ids.isValidId(" " + id));
        assertFalse(Ids.isValidId(id + "\n"));
        assertFalse(Ids.isValidId("HTTPS://" + id));
        assertFalse(Ids.isValidId("github.com//LeviOptimize"));
    }
}
