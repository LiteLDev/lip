package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.levimc.lip.catalog.Fixtures.RID;
import static org.levimc.lip.catalog.Fixtures.WIN;

import org.junit.Test;
import org.levimc.lip.internal.catalog.CatalogWire;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

public class CatalogIndexTest {
    private static List<String> keys(Package p) {
        List<String> keys = new ArrayList<>();
        for (Variant x : p.variants()) keys.add(x.key());
        return keys;
    }

    @Test
    public void testParsePackage() {
        Package p = Fixtures.pkg(Fixtures.HOLO);
        assertNotNull("LHolo has a client variant for android-arm64", p);
        assertEquals("github.com/MarmieQi/LHolo", p.identifier());
        assertEquals("MarmieQi", p.owner());
        assertEquals("https://github.com/MarmieQi/LHolo", p.url());
        assertEquals(Arrays.asList("26.61.0-beta.1", "26.60.0", "26.51.10"), p.versions());
        assertEquals(30L, p.stars());
        assertEquals("GPL-3.0", p.license());
        assertEquals("copyleft", p.licenseFamily());
        assertEquals(Arrays.asList("1.26.60", "1.26.51"), p.games().client());
        assertEquals(Collections.singletonMap("github.com/LiteLDev/LeviLamina", "26.60.*"), p.deps());
        Variant v = p.variants().get(0);
        assertEquals("github.com/MarmieQi/LHolo", v.packageArgument());
        assertNull("a package without a client entry is dropped", Fixtures.pkg(Fixtures.SERVER_ONLY));

        Package lse = Fixtures.pkg(Fixtures.LSE);
        assertNotNull(lse);
        assertEquals(120L, lse.stars());
        assertEquals(Arrays.asList("", "lua", "quickjs"), keys(lse));

        Package money = Fixtures.pkg(Fixtures.MONEY);
        assertEquals("", money.preferredVariant());
        assertEquals("github.com/LiteLDev/LegacyMoney", money.variants().get(0).packageArgument());
        assertEquals(Arrays.asList("0.9.2", "0.9.1"), money.versions());
        Map<String, String> deps = new HashMap<>();
        deps.put("github.com/LiteLDev/LeviLamina", "26.60.*");
        deps.put("github.com/LiteLDev/iListenAttentively", "0.18.*");
        assertEquals(deps, money.deps());
        assertEquals("permissive", money.licenseFamily());
    }

    @Test
    public void testPreferredVariantRuleA2() {
        CatalogWire.DetailDoc android = Fixtures.detailDoc(Fixtures.ANDROID);
        Package p = CatalogOps.parsePackage(android, "client", RID);
        assertEquals("client", p.preferredVariant());
        assertEquals(Arrays.asList("client", ""), keys(p));
        Package win = CatalogOps.parsePackage(android, "client", WIN);
        assertEquals("client", win.preferredVariant());
        assertEquals(Collections.singletonList("client"), keys(win));
        assertEquals(Collections.singletonList("client"), keys(CatalogOps.parsePackage(android, "client", "linux-x64")));
        assertNull(CatalogOps.parsePackage(android, "client", "osx-arm64"));
    }

    @Test
    public void testLicenseFamiliesAndFeaturedTags() {
        assertEquals("permissive", Catalog.licenseFamily("MIT"));
        assertEquals("permissive", Catalog.licenseFamily("Apache-2.0"));
        assertEquals("weak-copyleft", Catalog.licenseFamily("LGPL-3.0-only"));
        assertEquals("copyleft", Catalog.licenseFamily("GPL-3.0"));
        assertEquals("other", Catalog.licenseFamily("Proprietary"));
        assertEquals("none", Catalog.licenseFamily(""));
        assertEquals("none", Catalog.licenseFamily(null));
        assertEquals(13, Catalog.FEATURED_TAGS.size());
        assertEquals(Arrays.asList("relevance", "popularity", "updated", "newest"), Catalog.SORTS);
        for (FeaturedTag ft : Catalog.FEATURED_TAGS) {
            assertTrue(ft.labels().containsKey("en"));
            assertTrue(ft.labels().containsKey("zh-Hans"));
            assertTrue(ft.labels().containsKey("zh-Hant"));
        }
    }
}
