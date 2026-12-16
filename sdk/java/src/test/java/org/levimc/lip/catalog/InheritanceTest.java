package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

import java.util.Arrays;
import java.util.Collections;

/** lip-catalog(7), "Compatibility of the client": ranges inherited along dependencies. */
public class InheritanceTest {
    private static final String WIN = "win-x64";

    private static CatalogModels.Detail detail(String json) {
        return CatalogModels.Detail.parse(json);
    }

    private static InstallPlanner.Plan decide(CatalogModels.Variant v, String game) {
        InstallPlanner.Input in = new InstallPlanner.Input();
        in.variant = v;
        in.gameVersion = game;
        in.db = Fixtures.db();
        in.rid = WIN;
        return InstallPlanner.decide(in);
    }

    @Test
    public void rangesAreInheritedAlongDependencies() {
        // No games from the catalogue: addon -> lib -> core, whose 1.5.0 needs LeviLamina 26.60.* on 1.26.60.
        CatalogModels.Detail addon = detail("{\"id\": \"github.com/a/addon\", \"versions\": [{\"version\": \"1.0.0\", \"variants\": "
                + "{\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", \"deps\": {\"github.com/a/lib\": \"1.*\"}}]}}]}");
        CatalogModels.Detail lib = detail("{\"id\": \"github.com/a/lib\", \"versions\": [{\"version\": \"1.2.0\", \"variants\": "
                + "{\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", \"deps\": {\"github.com/a/core\": \"1.*\"}}]}}]}");
        CatalogModels.Detail core = detail("{\"id\": \"github.com/a/core\", \"versions\": ["
                + "{\"version\": \"2.0.0\", \"variants\": {\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", "
                + "\"deps\": {\"github.com/LiteLDev/LeviLamina#client\": \"26.61.*\"}}]}},"
                + "{\"version\": \"1.5.0\", \"variants\": {\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", "
                + "\"deps\": {\"github.com/LiteLDev/LeviLamina#client\": \"26.60.*\", \"github.com/LiteLDev/minecraft\": \"1.26.60\"}}]}}]}");
        Catalog.Index idx = Catalog.Index.build(Arrays.asList(addon, lib, core), WIN);
        CatalogModels.Package p = idx.find("github.com/a/addon");
        CatalogModels.Variant v = p.defaultVariant();
        CatalogModels.PackageFile f = v.files.get(0);
        assertTrue(f.inherited);
        assertEquals(Collections.singletonList("26.60.*"), f.llRanges);
        assertEquals(Collections.singletonList("1.26.60"), f.gameRanges);
        assertEquals(Collections.singletonList("26.60.*"), p.llRanges);
        assertEquals(InstallPlanner.BLOCK_GAME_UNSUPPORTED, decide(v, "1.26.51.01").blocker);
        InstallPlanner.Plan ok = decide(v, "1.26.60.05");
        assertEquals("", ok.blocker);
        assertTrue(ok.gameCompatible);
        // core declares its own ranges: nothing is inherited.
        assertFalse(idx.find("github.com/a/core").defaultVariant().files.get(0).inherited);
    }

    @Test
    public void aDependencyOutsideTheCatalogueGivesNothing() {
        CatalogModels.Detail addon = detail("{\"id\": \"github.com/a/addon\", \"versions\": [{\"version\": \"1.0.0\", \"variants\": "
                + "{\"\": [{\"side\": \"client\", \"platform\": \"win-x64\", \"deps\": {\"github.com/a/missing\": \"1.*\"}}]}}]}");
        CatalogModels.PackageFile f = Catalog.Index.build(Collections.singletonList(addon), WIN)
                .find("github.com/a/addon").defaultVariant().files.get(0);
        assertFalse(f.inherited);
        assertTrue(f.llRanges.isEmpty());
    }
}
