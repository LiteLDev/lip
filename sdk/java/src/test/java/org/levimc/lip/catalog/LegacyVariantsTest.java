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
import org.levimc.lip.internal.LegacyVariantsCore;

public class LegacyVariantsTest {
    @Test
    public void names() {
        assertEquals("", Catalog.legacyClientBase("client"));
        assertEquals("lua", Catalog.legacyClientBase("client_lua"));
        assertNull(Catalog.legacyClientBase("client_"));
        assertNull(Catalog.legacyClientBase("lua"));
        assertEquals("lua", LegacyVariantsCore.foldName("client_lua"));
        assertEquals("zeta", LegacyVariantsCore.foldName("zeta"));
        assertEquals("client_lua", LegacyVariantsCore.legacy("lua"));
        assertEquals("client", LegacyVariantsCore.legacy(""));
        assertTrue(LegacyVariantsCore.same("client_lua", "lua"));
        assertTrue(LegacyVariantsCore.same("client", ""));
        assertFalse(LegacyVariantsCore.same("client", "lua"));
        assertEquals("github.com/a/b", LegacyVariantsCore.displayIdentity("github.com/a/b#client"));
        assertEquals("github.com/a/b#lua", LegacyVariantsCore.displayIdentity("github.com/a/b#client_lua"));
        assertEquals("github.com/a/b#lua", LegacyVariantsCore.displayIdentity("github.com/a/b#lua"));
        assertEquals("github.com/a/b", LegacyVariantsCore.displayIdentity("github.com/a/b"));
    }

    private static List<String> sides(List<Entry> entries) {
        List<String> out = new ArrayList<>();
        for (Entry e : entries) out.add(e.side() + ":" + e.platform());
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
        Detail d = CatalogOps.parseDetailJson(FILE);
        assertEquals("client", d.latest().variant());
        assertEquals(Arrays.asList("client", ""), new ArrayList<>(d.versions().get(0).variants().keySet()));
        Map<String, List<Entry>> v = d.versions().get(1).variants();
        assertEquals(Arrays.asList("", "client", "lua", "client_other"), new ArrayList<>(v.keySet()));
        assertEquals(Arrays.asList("server:win-x64"), sides(v.get("")));
        assertEquals(Arrays.asList("server:win-x64", "client:android-arm64"), sides(v.get("client")));
    }

    @Test
    public void installVariant() {
        Detail d = CatalogOps.parseDetailJson(FILE);
        assertEquals("client_lua", Catalog.installVariant(d, "1.0.0", "lua"));
        assertEquals("client_zeta", Catalog.installVariant(d, "v1.0.0", "zeta"));
        assertEquals("other", Catalog.installVariant(d, "1.0.0", "other"));
        assertEquals("", Catalog.installVariant(d, "1.0.0", ""));
        assertEquals("client_lua", Catalog.installVariant(d, "1.0.0", "client_lua"));
        assertEquals("", Catalog.installVariant(d, "2.0.0", ""));
        assertEquals("lua", Catalog.installVariant(d, "3.0.0", "lua"));
        assertEquals("", Catalog.installVariant(null, "1.0.0", null));
    }
}
