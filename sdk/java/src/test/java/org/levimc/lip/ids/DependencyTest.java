package org.levimc.lip.ids;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.internal.SourceChecks;

import java.util.Arrays;

/** Dependency kinds (lip-package(7), "Dependency kinds"), package ids, specs, and Ids operations. */
public class DependencyTest {
    private static void classifies(String key, String kind, boolean isShort, String expanded, String id, String variant,
                                   String buildHint) throws LipException {
        DependencyKey d = Ids.classifyDependency(key, key.startsWith("@") ? "*" : "1.0.0");
        assertEquals(key, kind, d.kind());
        assertEquals(key, isShort, d.isShort());
        assertEquals(key, expanded, d.expanded());
        assertEquals(key, id, d.id());
        assertEquals(key, variant, d.variant());
        assertEquals(key, buildHint, d.buildHint());
    }

    private static void assertInvalidDep(String key, String value) {
        try {
            Ids.classifyDependency(key, value);
            fail("expected invalid: " + key + "=" + value);
        } catch (LipException e) {
            assertEquals(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, e.code());
        }
    }

    @Test
    public void sampleKinds() throws Exception {
        classifies("@modpack", "fake", false, "@modpack", null, null, null);
        classifies("github.com/LiteLDev/minecraft", "virtual", false, "github.com/LiteLDev/minecraft", SourceChecks.MINECRAFT, null, "");
        classifies("github.com/liteldev/MINECRAFT", "virtual", false, "github.com/liteldev/MINECRAFT", SourceChecks.MINECRAFT, null, "");
        classifies("github.com/LiteLDev/bds", "virtual", false, "github.com/LiteLDev/bds", SourceChecks.MINECRAFT, null, "");
        classifies("github.com/LiteLDev/bds#windows", "virtual", false, "github.com/LiteLDev/bds#windows", SourceChecks.MINECRAFT, null, "windows");
        classifies("minecraft", "virtual", true, "github.com/LiteLDev/minecraft", SourceChecks.MINECRAFT, null, "");
        classifies("bds#linux", "virtual", true, "github.com/LiteLDev/bds#linux", SourceChecks.MINECRAFT, null, "linux");
        classifies("BDS", "virtual", true, "github.com/LiteLDev/BDS", SourceChecks.MINECRAFT, null, "");
        classifies("LeviLamina", "normal", true, "github.com/LiteLDev/LeviLamina", "github.com/LiteLDev/LeviLamina", "", null);
        classifies("LeviLamina#client", "normal", true, "github.com/LiteLDev/LeviLamina#client", "github.com/LiteLDev/LeviLamina", "client", null);
        classifies("github.com/example/bds", "normal", false, "github.com/example/bds", "github.com/example/bds", "", null);
        classifies("example.com/LiteLDev/minecraft", "normal", false, "example.com/LiteLDev/minecraft", "example.com/LiteLDev/minecraft", "", null);
        classifies("github.com/LiteLDev/bds-plus", "normal", false, "github.com/LiteLDev/bds-plus", "github.com/LiteLDev/bds-plus", "", null);
        classifies("github.com/LiteLDev/minecraft/v2", "normal", false, "github.com/LiteLDev/minecraft/v2", "github.com/LiteLDev/minecraft/v2", "", null);
        classifies("curseforge.com/123456", "normal", false, "curseforge.com/123456", "curseforge.com/123456", "", null);
        assertInvalidDep("@modpack", "1.0.0");
        assertInvalidDep("@modpack", "");
        for (String bad : Arrays.asList("minecraft#client", "github.com/LiteLDev/Minecraft#server", "bds#client",
                "github.com/LiteLDev/bds#android", "LeviLamina#", "minecraft#", "a//b", "")) {
            assertInvalidDep(bad, "1.0.0");
        }
        classifies("@library", "fake", false, "@library", null, null, null);
        assertInvalidDep("@library", "1");
        assertEquals("ignored", Ids.classifyDependency("@future", "").kind());
        classifies("minecraft#linux", "virtual", true, "github.com/LiteLDev/minecraft#linux", SourceChecks.MINECRAFT, null, "linux");
        classifies("github.com/LiteLDev/Minecraft#windows", "virtual", false, "github.com/LiteLDev/Minecraft#windows", SourceChecks.MINECRAFT, null, "windows");
    }

    @Test
    public void conformance() throws Exception {
        JsonObject f = Conformance.json("ids/depkinds.json").getAsJsonObject();
        int n = 0;
        for (JsonElement e : f.getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            String what = c.get("description").getAsString();
            DependencyKey d = Ids.classifyDependency(c.get("key").getAsString(), c.get("value").getAsString());
            // REQ-PKG-002, INV-SDK-001: keep the written key alongside its classification and expansion.
            assertEquals(what, c.get("key").getAsString(), d.key());
            assertEquals(what, c.get("kind").getAsString(), d.kind());
            assertEquals(what, c.get("short").getAsBoolean(), d.isShort());
            assertEquals(what, c.get("expanded").getAsString(), d.expanded());
            assertEquals(what, str(c.get("id")), d.id());
            assertEquals(what, str(c.get("variant")), d.variant());
            assertEquals(what, str(c.get("buildHint")), d.buildHint());
            assertEquals(what, str(c.get("canonical")), d.canonical());
            n++;
        }
        // REQ-PKG-002, INV-SDK-001: invalid marker values and unsupported game variants.
        for (JsonElement e : f.getAsJsonArray("invalid")) {
            JsonObject c = e.getAsJsonObject();
            assertInvalidDep(c.get("key").getAsString(), c.get("value").getAsString());
        }
        assertTrue(n > 0);
    }

    private static String str(JsonElement e) {
        return e == null || e.isJsonNull() ? null : e.getAsString();
    }

    @Test
    public void idsHelpers() {
        assertTrue(Ids.isValidId("github.com/LiteLDev/LeviLamina"));
        assertFalse(Ids.isValidId("-x"));
        assertTrue(Ids.isValidVariant(""));
        assertTrue(Ids.isValidVariant("client"));
        assertTrue(Ids.isValidVariant("lua/sub"));
        assertFalse(Ids.isValidVariant("Bad"));
        assertEquals("github.com/liteldev/levilamina", Ids.packageKey("github.com/LiteLDev/LeviLamina"));
        assertEquals("github.com/a/b", Ids.identity("github.com/a/b", ""));
        assertEquals("github.com/a/b#lua", Ids.identity("github.com/a/b", "lua"));
        assertEquals("mcpack/abc", Ids.displayId("levimc.internal/mcpack/abc"));
        assertEquals("github.com/a/b", Ids.displayId("github.com/a/b"));
        assertTrue(SourceChecks.isLiteLDev("github.com/liteldev/LeviLamina"));
        assertFalse(SourceChecks.isLiteLDev("github.com/LiteLDev"));
        assertTrue(SourceChecks.isGame("GitHub.com/LiteLDev/BDS"));
    }

    @Test
    public void specs() {
        PackageSpec s = Ids.parseSpec("github.com/a/b#lua@1.0.0");
        assertNotNull(s);
        assertEquals("github.com/a/b", s.id());
        assertEquals("lua", s.variant());
        assertEquals("1.0.0", s.version());
        assertEquals("github.com/a/b#lua@1.0.0", s.toString());
        assertEquals("github.com/a/b", Ids.parseSpec("github.com/a/b").toString());
        assertNull(Ids.parseSpec("github.com/a/b").version());
        assertEquals("github.com/LiteLDev/LeviLamina#client@1.0.0", Ids.parseSpec("LeviLamina#client@1.0.0").toString());
        for (String bad : Arrays.asList("", "-a/b", "a//b@1", "github.com/a/b#", "github.com/a/b@")) {
            assertNull(bad, Ids.parseSpec(bad));
        }
    }

    @Test
    public void deepLinkFromArgs() {
        assertEquals("levimc://install/a", Ids.linkFromArgs(Arrays.asList("x", "--uri", "levimc://install/a")));
        assertEquals("levimc://install/b", Ids.linkFromArgs(Arrays.asList("--URI=levimc://install/b")));
        assertEquals("levimc://install/c", Ids.linkFromArgs(Arrays.asList("run", "levimc://install/c")));
        assertNull(Ids.linkFromArgs(Arrays.asList("run", "x")));
        assertEquals("levimc://install/d", Ids.linkFromArgs(Arrays.asList("--Uri", "levimc://install/d")));
    }

    @Test
    public void libraries() {
        java.util.Map<String, String> lib = java.util.Collections.singletonMap("@library", "*");
        assertTrue(SourceChecks.declaresLibrary("github.com/someone/runtime", lib));
        assertFalse(SourceChecks.declaresLibrary("github.com/someone/runtime", java.util.Collections.singletonMap("@library", "1")));
        assertFalse(SourceChecks.declaresLibrary("github.com/someone/runtime", null));
        assertFalse(SourceChecks.declaresLibrary("github.com/someone/runtime", java.util.Collections.singletonMap("@Library", "*")));
        assertEquals(5, SourceChecks.IMPLICIT_LIBRARY.size());
        for (String id : SourceChecks.IMPLICIT_LIBRARY) assertTrue(id, SourceChecks.declaresLibrary(id, null));
        assertTrue(SourceChecks.declaresLibrary("github.com/liteldev/leviLamina", null));
        assertTrue(SourceChecks.declaresLibrary("github.com/LiteLDev/LeviLamina#client", null));
        assertTrue(SourceChecks.declaresLibrary("GitHub.com/LiteLDev/PRELOADER", java.util.Collections.<String, String>emptyMap()));
        assertFalse(SourceChecks.declaresLibrary("github.com/LiteLDev/mimalloc", null));
        assertFalse(SourceChecks.declaresLibrary("github.com/LiteLDev/LeviLamina/v2", null));
        assertFalse(SourceChecks.declaresLibrary(null, null));
    }

    @Test
    public void libraryConformance() {
        if (!Conformance.file("ids/library.json").isFile()) return;
        JsonObject f = Conformance.json("ids/library.json").getAsJsonObject();
        java.util.List<String> implicit = new java.util.ArrayList<>();
        for (JsonElement e : f.getAsJsonArray("implicitLibrary")) implicit.add(e.getAsString());
        assertEquals(implicit, SourceChecks.IMPLICIT_LIBRARY);
        int n = 0;
        for (JsonElement e : f.getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            java.util.Map<String, String> deps = new java.util.LinkedHashMap<>();
            for (java.util.Map.Entry<String, JsonElement> d : c.getAsJsonObject("deps").entrySet()) {
                deps.put(d.getKey(), d.getValue().getAsString());
            }
            assertEquals(c.get("description").getAsString(), c.get("library").getAsBoolean(),
                    SourceChecks.declaresLibrary(c.get("id").getAsString(), deps));
            n++;
        }
        assertTrue(n > 0);
    }
}
