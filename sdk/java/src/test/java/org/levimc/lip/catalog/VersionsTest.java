package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.Test;
import org.levimc.lip.internal.VersionsInternal;
import org.levimc.lip.versions.Versions;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

public class VersionsTest {
    @Test
    public void testCompare() {
        List<String> list = new ArrayList<>(Arrays.asList("1.0.0-rc.1", "v1.0.0", "0.9.10", "0.9.2", "nightly",
                "1.0.0-beta", "1.0.0-rc.10", "1.0.0-rc.2", "abc"));
        list.sort((a, b) -> -Versions.compare(a, b));
        assertEquals(Arrays.asList("v1.0.0", "1.0.0-rc.10", "1.0.0-rc.2", "1.0.0-rc.1", "1.0.0-beta", "0.9.10",
                "0.9.2", "nightly", "abc"), list);
    }

    @Test
    public void testCompareVersions() {
        assertEquals(0, Integer.signum(VersionsInternal.compareVersions("1.21.50.07", "1.21.50.7")));
        assertEquals(1, Integer.signum(VersionsInternal.compareVersions("1.21.100", "1.21.99")));
        assertEquals(0, Integer.signum(VersionsInternal.compareVersions("1.21", "1.21.0")));
        assertEquals(-1, Integer.signum(VersionsInternal.compareVersions("1.26.0", "1.26.0.1")));
        assertEquals(-1, Integer.signum(VersionsInternal.compareVersions("0.9.2", "0.9.10")));
    }

    @Test
    public void testLoaderList() {
        String file = "{\"id\":\"github.com/LiteLDev/LeviLamina\",\"versions\":["
                + "{\"version\":\"1.3.0\",\"builds\":{\"client\":[\"1.21.60.10\"]}},"
                + "{\"version\":\"1.2.0-rc.1\",\"builds\":{\"client\":[\"v1.21.50.07\",\" 1.21.70.01\",\"1.21.x\"]}},"
                + "{\"version\":\"1.1.0\",\"builds\":{\"client\":[\"1.21.50.07\",\"1.21.50.07\"]}},"
                + "{\"version\":\"\",\"builds\":{\"client\":[\"1.21.80.01\"]}},"
                + "{\"version\":\"1.0.5\",\"builds\":{\"server\":[\"1.21.50\"]}},"
                + "{\"version\":\"1.0.0\",\"builds\":{\"client\":[\"1.21.50.7\"]}}]}";
        LoaderList db = LoaderList.fromDetail(CatalogOps.parseDetailJson(file));
        assertEquals(Arrays.asList("1.2.0-rc.1", "1.1.0", "1.0.0"), db.versions("1.21.50.07"));
        assertEquals(Arrays.asList("1.2.0-rc.1", "1.1.0", "1.0.0"), db.versions("v1.21.50.7"));
        assertTrue(db.versions("1.21.x").isEmpty());
        assertEquals(Arrays.asList("1.21.60.10", "v1.21.50.07", "1.21.50.7", "1.21.50.07"), db.games());
        assertTrue(LoaderList.fromDetail(null).isEmpty());
        assertTrue(Versions.gamesEqual("V1.26.60.05", "1.26.60.5"));
        assertFalse(Versions.gamesEqual("1.26.60", "1.26.60.0"));
        assertTrue(Catalog.compatibleWithRanges("1.4.2", Arrays.asList("2.x", "1.4.*")));
        assertFalse(Catalog.compatibleWithRanges("1.4.2", null));
        assertFalse(Catalog.compatibleWithRanges("", Collections.singletonList("*")));
    }
}
