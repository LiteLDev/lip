package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.levimc.lip.catalog.Fixtures.RID;

import org.junit.Test;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.internal.catalog.CatalogWire;
import org.levimc.lip.versions.Versions;

import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

public class CatalogGamesTest {
    private static final List<String> G60 = Collections.singletonList("1.26.60");

    private static LoaderList db() {
        Map<String, List<String>> raw = new LinkedHashMap<>();
        raw.put("1.26.51.01", Arrays.asList("26.51.0", "26.51.1"));
        raw.put("1.26.60.05", Arrays.asList("26.60.0", "26.60.4"));
        raw.put("1.26.61.02", Arrays.asList("26.60.4"));
        return LoaderLists.of(raw);
    }

    @Test
    public void readsTheGamesOfTheClient() {
        String entry = "{\"side\":\"client\",\"platform\":\"" + RID + "\",\"deps\":{\"LeviLamina#client\":\"26.60.*\"}}";
        CatalogWire.DetailDoc d = CatalogWire.GSON.fromJson("{\"id\":\"github.com/o/r\",\"gameVersions\":[\"1.21.130\"],"
                + "\"games\":{\"server\":[\"1.26.60\",\"1.26.51\"],\"client\":[\" 1.26.61 \",\"1.26.60\",\"\"]},\"versions\":["
                + "{\"version\":\"1.0.0\",\"games\":{\"client\":[\"1.26.60\"]},\"variants\":{\"\":[" + entry + "]}},"
                + "{\"version\":\"0.9.0\",\"games\":{\"server\":[\"1.26.51\"]},\"variants\":{\"\":[" + entry + "]}},"
                + "{\"version\":\"0.8.0\",\"games\":{\"client\":[]},\"variants\":{\"\":[" + entry + "]}}]}", CatalogWire.DetailDoc.class);
        Package p = CatalogOps.parsePackage(d, "client", RID);
        assertEquals(Arrays.asList("1.26.61", "1.26.60"), p.games().client());
        List<VariantVersion> files = p.variants().get(0).versions();
        assertEquals("1.0.0", files.get(0).version());
        assertEquals(G60, files.get(0).games());
        assertNull(files.get(1).games());
        assertNull(files.get(2).games());
    }

    @Test
    public void runsOnAndDecideRespectCatalogGamesAndLoaderList() {
        DetailVersion dv = new DetailVersion("1.0.0", 4, "",
                Collections.singletonMap("", Collections.singletonList(
                        new Entry("client", RID, Collections.singletonMap("github.com/LiteLDev/LeviLamina#client", "26.60.*")))),
                new Games(null, G60), null);
        assertTrue(Catalog.runsOn(dv, "", Versions.parseGame("1.26.60.05"), db()));
        assertFalse(Catalog.runsOn(dv, "", Versions.parseGame("1.26.61.02"), db()));

        VariantVersion vv = new VariantVersion("1.0.0", false, Collections.<String, String>emptyMap(),
                Collections.singletonList("26.60.*"), Collections.<String>emptyList(), G60, false);
        Variant v = new Variant("", "github.com/o/r", Collections.singletonList(vv));
        InstallPlan blocked = Catalog.decide(new PlanInput(v, null, Versions.parseGame("1.26.61.02"), db(),
                new InstallState(false, false, null, null), new InstallState(false, false, null, null), null));
        assertEquals(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED, blocked.blocker());

        InstallPlan ok = Catalog.decide(new PlanInput(v, null, Versions.parseGame("1.26.60.05"), db(),
                new InstallState(false, false, null, null), new InstallState(false, false, null, null), null));
        assertNull(ok.blocker());
        assertEquals("install", ok.action());
        assertTrue(ok.needsLoader());
        assertEquals("26.60.4", ok.loaderVersion());
        assertEquals(Arrays.asList("26.60.4", "26.60.0"), ok.loaderChoices());

        // Mark action when already implicitly installed at same version
        InstallPlan mark = Catalog.decide(new PlanInput(v, "1.0.0", Versions.parseGame("1.26.60.05"), db(),
                new InstallState(true, true, "26.60.4", null), new InstallState(true, false, "1.0.0", null), null));
        assertNull(mark.blocker());
        assertEquals("mark", mark.action());
        assertFalse(mark.needsLoader());
    }
}
