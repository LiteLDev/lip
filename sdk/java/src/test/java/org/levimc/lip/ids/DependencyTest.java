package org.levimc.lip.ids;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;

import java.util.Arrays;

/** Dependency kinds (lip-package(7), "Dependency kinds"), package ids and specs. */
public class DependencyTest {
    private static void classifies(String key, String kind, boolean isShort, String expanded, String id, String variant,
                                   String buildHint) {
        Dependency d = Dependency.classify(key, key.startsWith("@") ? "*" : "1.0.0");
        String k = d.ignored() ? "ignored" : d.kind.name().toLowerCase(java.util.Locale.ROOT);
        assertEquals(key, kind, k);
        assertEquals(key, isShort, d.isShort);
        assertEquals(key, expanded, d.expanded);
        assertEquals(key, id, d.id);
        assertEquals(key, variant, d.variant);
        assertEquals(key, buildHint, d.buildHint);
    }

    @Test
    public void sampleKinds() {
        classifies("@modpack", "fake", false, "@modpack", null, null, null);
        classifies("github.com/LiteLDev/minecraft", "virtual", false, "github.com/LiteLDev/minecraft", PackageId.MINECRAFT, null, "");
        classifies("github.com/liteldev/MINECRAFT", "virtual", false, "github.com/liteldev/MINECRAFT", PackageId.MINECRAFT, null, "");
        classifies("github.com/LiteLDev/bds", "virtual", false, "github.com/LiteLDev/bds", PackageId.MINECRAFT, null, "");
        classifies("github.com/LiteLDev/bds#windows", "virtual", false, "github.com/LiteLDev/bds#windows", PackageId.MINECRAFT, null, "windows");
        classifies("minecraft", "virtual", true, "github.com/LiteLDev/minecraft", PackageId.MINECRAFT, null, "");
        classifies("bds#linux", "virtual", true, "github.com/LiteLDev/bds#linux", PackageId.MINECRAFT, null, "linux");
        classifies("BDS", "virtual", true, "github.com/LiteLDev/BDS", PackageId.MINECRAFT, null, "");
        classifies("LeviLamina", "normal", true, "github.com/LiteLDev/LeviLamina", "github.com/LiteLDev/LeviLamina", "", null);
        classifies("LeviLamina#client", "normal", true, "github.com/LiteLDev/LeviLamina#client", "github.com/LiteLDev/LeviLamina", "client", null);
        classifies("github.com/example/bds", "normal", false, "github.com/example/bds", "github.com/example/bds", "", null);
        classifies("example.com/LiteLDev/minecraft", "normal", false, "example.com/LiteLDev/minecraft", "example.com/LiteLDev/minecraft", "", null);
        classifies("github.com/LiteLDev/bds-plus", "normal", false, "github.com/LiteLDev/bds-plus", "github.com/LiteLDev/bds-plus", "", null);
        classifies("github.com/LiteLDev/minecraft/v2", "normal", false, "github.com/LiteLDev/minecraft/v2", "github.com/LiteLDev/minecraft/v2", "", null);
        classifies("curseforge.com/123456", "normal", false, "curseforge.com/123456", "curseforge.com/123456", "", null);
        assertNull(Dependency.check("@modpack", "*"));
        assertNotNull(Dependency.check("@modpack", "1.0.0"));
        assertNotNull(Dependency.check("@modpack", ""));
        assertNull(Dependency.check("minecraft", "1.21.130"));
        for (String bad : Arrays.asList("minecraft#client", "github.com/LiteLDev/Minecraft#server", "bds#client",
                "github.com/LiteLDev/bds#android", "LeviLamina#", "minecraft#", "a//b", "")) {
            assertNotNull(bad, Dependency.check(bad, "1.0.0"));
        }
        // D3': @library marks a library; another @ key is fake and ignored, whatever its value.
        classifies("@library", "fake", false, "@library", null, null, null);
        assertNull(Dependency.check("@library", "*"));
        assertNotNull(Dependency.check("@library", "1"));
        assertNull(Dependency.check("@other", "1.0.0"));
        assertEquals(DependencyKind.FAKE, Dependency.classify("@future", "").kind);
        // minecraft takes the build hints; bds#v is minecraft#v.
        classifies("minecraft#linux", "virtual", true, "github.com/LiteLDev/minecraft#linux", PackageId.MINECRAFT, null, "linux");
        classifies("github.com/LiteLDev/Minecraft#windows", "virtual", false, "github.com/LiteLDev/Minecraft#windows", PackageId.MINECRAFT, null, "windows");
    }

    /** conformance/ids/depkinds.json, once the fixture is in the tree. */
    @Test
    public void conformance() {
        if (!Conformance.file("ids/depkinds.json").isFile()) return;
        JsonObject f = Conformance.json("ids/depkinds.json").getAsJsonObject();
        int n = 0;
        for (JsonElement e : f.getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            classifies(c.get("key").getAsString(), c.get("kind").getAsString(), c.get("short").getAsBoolean(),
                    c.get("expanded").getAsString(), str(c.get("id")), str(c.get("variant")), str(c.get("buildHint")));
            String what = c.get("description").getAsString();
            assertNull(what, Dependency.check(c.get("key").getAsString(), c.get("value").getAsString()));
            Dependency d = Dependency.classify(c.get("key").getAsString(), c.get("value").getAsString());
            if (c.has("canonical")) assertEquals(what, str(c.get("canonical")), d.canonical());
            n++;
        }
        for (JsonElement e : f.getAsJsonArray("invalid")) {
            JsonObject c = e.getAsJsonObject();
            assertNotNull(c.get("description").getAsString(), Dependency.check(c.get("key").getAsString(), c.get("value").getAsString()));
        }
        assertTrue(n > 0);
    }

    private static String str(JsonElement e) {
        return e == null || e.isJsonNull() ? null : e.getAsString();
    }

    @Test
    public void ids() {
        assertTrue(PackageId.isValid("github.com/LiteLDev/LeviLamina"));
        assertFalse(PackageId.isValid("-x"));
        assertTrue(PackageId.isLiteLDev("github.com/liteldev/LeviLamina"));
        assertFalse(PackageId.isLiteLDev("github.com/LiteLDev"));
        assertFalse(PackageId.isLiteLDev("github.com/GroupMountain/x"));
        assertTrue(PackageId.isGame("GitHub.com/LiteLDev/BDS"));
        assertEquals("github.com/LiteLDev/bds#x", PackageId.expandShort("bds#x"));
        assertEquals("@modpack", PackageId.expandShort("@modpack"));
    }

    @Test
    public void specs() {
        PackageSpec s = PackageSpec.parse("github.com/a/b#lua@1.0.0");
        assertEquals("github.com/a/b", s.id);
        assertEquals("lua", s.variant);
        assertEquals("1.0.0", s.version);
        assertEquals("github.com/a/b#lua@1.0.0", s.toString());
        assertEquals("github.com/a/b", PackageSpec.parse("github.com/a/b").toString());
        assertNull(PackageSpec.parse("github.com/a/b").version);
        assertEquals("github.com/LiteLDev/LeviLamina#client@1.0.0", PackageSpec.parse("LeviLamina#client@1.0.0").toString());
        for (String bad : Arrays.asList("", "-a/b", "a//b@1")) {
            try {
                PackageSpec.parse(bad);
                throw new AssertionError(bad);
            } catch (IllegalArgumentException expected) {
                // not a package id
            }
        }
    }

    @Test
    public void deepLinkFromArgs() {
        assertEquals("levimc://install/a", DeepLink.linkFromArgs(Arrays.asList("x", "--uri", "levimc://install/a")));
        assertEquals("levimc://install/b", DeepLink.linkFromArgs(Arrays.asList("--URI=levimc://install/b")));
        assertEquals("levimc://install/c", DeepLink.linkFromArgs(Arrays.asList("run", "levimc://install/c")));
        assertNull(DeepLink.linkFromArgs(Arrays.asList("run", "x")));
        assertEquals("levimc://install/d", DeepLink.linkFromArgs(Arrays.asList("--Uri", "levimc://install/d")));
    }

    /** @library, explicit or implicit (the transitional list of lip-package(7), "Dependency kinds"). */
    @Test
    public void libraries() {
        java.util.Map<String, String> lib = java.util.Collections.singletonMap("@library", "*");
        assertTrue(Dependency.declaresLibrary("github.com/someone/runtime", lib));
        assertFalse(Dependency.declaresLibrary("github.com/someone/runtime", java.util.Collections.singletonMap("@library", "1")));
        assertFalse(Dependency.declaresLibrary("github.com/someone/runtime", null));
        assertFalse(Dependency.declaresLibrary("github.com/someone/runtime", java.util.Collections.singletonMap("@Library", "*")));
        assertEquals(5, Dependency.IMPLICIT_LIBRARY.size());
        for (String id : Dependency.IMPLICIT_LIBRARY) assertTrue(id, Dependency.declaresLibrary(id, null));
        assertTrue(Dependency.declaresLibrary("github.com/liteldev/leviLamina", null));
        assertTrue(Dependency.declaresLibrary("github.com/LiteLDev/LeviLamina#client", null));
        assertTrue(Dependency.declaresLibrary("GitHub.com/LiteLDev/PRELOADER", java.util.Collections.<String, String>emptyMap()));
        assertFalse(Dependency.declaresLibrary("github.com/LiteLDev/mimalloc", null));
        assertFalse(Dependency.declaresLibrary("github.com/LiteLDev/LeviLamina/v2", null));
        assertFalse(Dependency.declaresLibrary(null, null));
    }

    /** conformance/ids/library.json: @library, declared or implicit. */
    @Test
    public void libraryConformance() {
        if (!Conformance.file("ids/library.json").isFile()) return;
        JsonObject f = Conformance.json("ids/library.json").getAsJsonObject();
        java.util.List<String> implicit = new java.util.ArrayList<>();
        for (JsonElement e : f.getAsJsonArray("implicitLibrary")) implicit.add(e.getAsString());
        assertEquals(implicit, Dependency.IMPLICIT_LIBRARY);
        int n = 0;
        for (JsonElement e : f.getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            java.util.Map<String, String> deps = new java.util.LinkedHashMap<>();
            for (java.util.Map.Entry<String, JsonElement> d : c.getAsJsonObject("deps").entrySet()) {
                deps.put(d.getKey(), d.getValue().getAsString());
            }
            assertEquals(c.get("description").getAsString(), c.get("library").getAsBoolean(),
                    Dependency.declaresLibrary(c.get("id").getAsString(), deps));
            n++;
        }
        assertTrue(n > 0);
    }
}
