package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.Map;

import org.junit.Test;

public class LegacyVariantsTest {
    @Test
    public void names() {
        assertEquals("", LegacyVariants.base("client"));
        assertEquals("lua", LegacyVariants.base("client_lua"));
        assertNull(LegacyVariants.base("client_"));
        assertNull(LegacyVariants.base("lua"));
        assertEquals("lua", LegacyVariants.foldName("client_lua"));
        assertEquals("zeta", LegacyVariants.foldName("zeta"));
        assertEquals("client_lua", LegacyVariants.legacy("lua"));
        assertEquals("client", LegacyVariants.legacy(""));
        assertTrue(LegacyVariants.same("client_lua", "lua"));
        assertTrue(LegacyVariants.same("client", ""));
        assertFalse(LegacyVariants.same("client", "lua"));
        assertEquals("github.com/a/b", LegacyVariants.displayIdentity("github.com/a/b#client"));
        assertEquals("github.com/a/b#lua", LegacyVariants.displayIdentity("github.com/a/b#client_lua"));
        assertEquals("github.com/a/b#lua", LegacyVariants.displayIdentity("github.com/a/b#lua"));
        assertEquals("github.com/a/b", LegacyVariants.displayIdentity("github.com/a/b"));
    }

    private static List<String> sides(List<CatalogModels.Detail.Entry> entries) {
        List<String> out = new ArrayList<>();
        for (CatalogModels.Detail.Entry e : entries) out.add(e.side + ":" + e.platform);
        return out;
    }

    private static final String FILE = "{\"id\":\"github.com/a/b\",\"latest\":{\"version\":\"1.0.0\",\"variant\":\"client\"},\"versions\":["
            + "{\"version\":\"2.0.0\",\"format\":4,\"variants\":{\"client\":[{\"side\":\"client\",\"platform\":\"android-arm64\"}],"
            + "\"\":[{\"side\":\"client\",\"platform\":\"win-x64\"}]}},"
            + "{\"version\":\"1.0.0\",\"variants\":{"
            + "\"\":[{\"side\":\"server\",\"platform\":\"win-x64\"}],"
            + "\"client\":[{\"side\":\"server\",\"platform\":\"win-x64\"},{\"side\":\"client\",\"platform\":\"android-arm64\"}],"
            + "\"lua\":[{\"side\":\"server\",\"platform\":\"win-x64\"},{\"side\":\"client\",\"platform\":\"android-arm64\"}],"
            + "\"client_other\":[{\"side\":\"server\",\"platform\":\"win-x64\"}]}}]}";

    @Test
    public void readsTheVariantsAsTheFileHasThem() {
        // The catalogue folds; a client folds nothing, even a version that still looks unfolded.
        CatalogModels.Detail d = CatalogModels.Detail.parse(FILE);
        assertEquals("client", d.latest.variant);
        assertEquals(Arrays.asList("client", ""), new ArrayList<>(d.versions.get(0).variants.keySet()));
        Map<String, List<CatalogModels.Detail.Entry>> v = d.versions.get(1).variants;
        assertEquals(Arrays.asList("", "client", "lua", "client_other"), new ArrayList<>(v.keySet()));
        assertEquals(Arrays.asList("server:win-x64"), sides(v.get("")));
        assertEquals(Arrays.asList("server:win-x64", "client:android-arm64"), sides(v.get("client")));
    }

    @Test
    public void installVariant() {
        CatalogModels.Detail d = CatalogModels.Detail.parse(FILE);
        LegacyVariants.Request r = LegacyVariants.installVariant(d, "1.0.0", "lua");
        assertEquals("client_lua", r.variant);
        assertTrue(r.fallback);
        r = LegacyVariants.installVariant(d, "v1.0.0", "zeta");
        assertEquals("a version that is not of format 4 asks for its legacy variant", "client_zeta", r.variant);
        assertTrue(r.fallback);
        r = LegacyVariants.installVariant(d, "1.0.0", "other");
        assertEquals("the file has a variant client_other: asked for as named", "other", r.variant);
        assertFalse(r.fallback);
        r = LegacyVariants.installVariant(d, "1.0.0", "");
        assertEquals("the file has a variant client: asked for as named", "", r.variant);
        assertFalse(r.fallback);
        r = LegacyVariants.installVariant(d, "1.0.0", "client_lua");
        assertEquals("client_lua", r.variant);
        assertFalse("a legacy variant is asked for as named", r.fallback);
        r = LegacyVariants.installVariant(d, "2.0.0", "");
        assertEquals("format 4", "", r.variant);
        assertFalse(r.fallback);
        r = LegacyVariants.installVariant(d, "3.0.0", "lua");
        assertEquals("a version the file does not have", "lua", r.variant);
        assertFalse(r.fallback);
        r = LegacyVariants.installVariant(null, "1.0.0", null);
        assertEquals("", r.variant);
        assertFalse(r.fallback);
    }
}
