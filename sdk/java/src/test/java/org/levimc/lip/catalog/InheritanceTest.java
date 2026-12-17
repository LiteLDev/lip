package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import org.junit.Test;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.internal.catalog.CatalogWire;
import org.levimc.lip.versions.Versions;

import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/** lip-catalog(7), "Compatibility of the client": ranges inherited along dependencies. */
public class InheritanceTest {
    private static final String WIN = "win-x64";

    private static CatalogWire.DetailDoc doc(String json) {
        return CatalogWire.GSON.fromJson(json, CatalogWire.DetailDoc.class);
    }

    private static InstallPlan decide(Variant v, String game) {
        return Catalog.decide(new PlanInput(v, null, Versions.parseGame(game), Fixtures.db(),
                new InstallState(false, false, null, null),
                new InstallState(false, false, null, null), null));
    }

    @Test
    public void rangesAreInheritedAlongDependencies() {
        CatalogWire.DetailDoc addon = doc("{\"id\": \"github.com/a/addon\", \"versions\": [{\"version\": \"1.0.0\", \"variants\": "
                + "{\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", \"deps\": {\"github.com/a/lib\": \"1.*\"}}]}}]}");
        CatalogWire.DetailDoc lib = doc("{\"id\": \"github.com/a/lib\", \"versions\": [{\"version\": \"1.2.0\", \"variants\": "
                + "{\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", \"deps\": {\"github.com/a/core\": \"1.*\"}}]}}]}");
        CatalogWire.DetailDoc core = doc("{\"id\": \"github.com/a/core\", \"versions\": ["
                + "{\"version\": \"2.0.0\", \"variants\": {\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", "
                + "\"deps\": {\"github.com/LiteLDev/LeviLamina#client\": \"26.61.*\"}}]}},"
                + "{\"version\": \"1.5.0\", \"variants\": {\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", "
                + "\"deps\": {\"github.com/LiteLDev/LeviLamina#client\": \"26.60.*\", \"github.com/LiteLDev/minecraft\": \"1.26.60\"}}]}}]}");
        List<Package> idx = CatalogOps.buildPackages(Arrays.asList(addon, lib, core), "client", WIN);
        Package p = idx.get(0);
        Variant v = p.variants().get(0);
        VariantVersion f = v.versions().get(0);
        assertEquals(Collections.singletonList("26.60.*"), f.loaderRanges());
        assertEquals(Collections.singletonList("1.26.60"), f.gameRanges());
        assertEquals(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED, decide(v, "1.26.51.01").blocker());
        InstallPlan ok = decide(v, "1.26.60.05");
        assertNull(ok.blocker());
    }

    @Test
    public void aDependencyOutsideTheCatalogueGivesNothing() {
        CatalogWire.DetailDoc addon = doc("{\"id\": \"github.com/a/addon\", \"versions\": [{\"version\": \"1.0.0\", \"variants\": "
                + "{\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", \"deps\": {\"github.com/a/missing\": \"1.*\"}}]}}]}");
        VariantVersion f = CatalogOps.buildPackages(Collections.singletonList(addon), "client", WIN)
                .get(0).variants().get(0).versions().get(0);
        assertTrue(f.loaderRanges().isEmpty());
    }
}
