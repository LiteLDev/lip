package org.levimc.lip.catalog;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;

import org.junit.Test;
import org.levimc.lip.internal.VersionsInternal;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

public class SetupTargetTest {
    private static final List<String> NONE = Collections.emptyList();

    private static LoaderList db() {
        Map<String, List<String>> raw = new LinkedHashMap<>();
        raw.put("1.26.51.01", Arrays.asList("26.51.0", "26.51.1"));
        raw.put("1.26.60.05", Arrays.asList("26.60.0", "26.60.4", "26.60.5-rc.1"));
        raw.put("1.26.61.02", Arrays.asList("26.60.4"));
        return LoaderLists.of(raw);
    }

    private static final List<GameVersion> RELEASES = Arrays.asList(
            Versions.parseGame("1.26.61.2"),
            Versions.parseGame("1.26.60.5"),
            Versions.parseGame("1.26.51.1"),
            VersionsInternal.parseGame("1.26.70.20", true));

    @Test
    public void setsUpByExactLoaderVersion() {
        SetupTarget t = Catalog.setupTarget(Collections.singletonList("26.51.0"), NONE, db(), RELEASES);
        assertEquals("26.51.0", t.loader());
        assertEquals("1.26.51.1", t.game().build());
        assertNull(Catalog.setupTarget(Collections.singletonList("9.9.9"), NONE, db(), RELEASES));
        assertNull(Catalog.setupTarget(NONE, NONE, db(), RELEASES));
    }

    @Test
    public void gameDependencyAloneSetsUpNewestReleaseWithoutLoader() {
        SetupTarget t = Catalog.setupTarget(NONE, Collections.singletonList(">=1.26.50 <1.26.61"), null, RELEASES);
        assertEquals("1.26.60.5", t.game().build());
        assertNull(t.loader());
        // Previews are never selected
        assertEquals("1.26.61.2", Catalog.setupTarget(NONE, Collections.singletonList(">=1.26.0"), null, RELEASES).game().build());
        assertNull(Catalog.setupTarget(NONE, Collections.singletonList("1.27.x"), null, RELEASES));
        assertNull(Catalog.setupTarget(NONE, Collections.singletonList("1.26.70"), null, RELEASES));
    }

    @Test
    public void gameDependencyNarrowsLoaderGames() {
        SetupTarget t = Catalog.setupTarget(Collections.singletonList("26.60.*"), Collections.singletonList("1.26.60"), db(), RELEASES);
        assertEquals("26.60.4", t.loader());
        assertEquals("1.26.60.5", t.game().build());
        assertNull(Catalog.setupTarget(Collections.singletonList("26.60.*"), Collections.singletonList("1.26.51"), db(), RELEASES));
    }

    @Test
    public void picksStableLoaderNewestFirstAndNewestReleasedGame() {
        SetupTarget t = Catalog.setupTarget(Collections.singletonList("26.60.*"), NONE, db(), RELEASES);
        assertEquals("26.60.4", t.loader());
        assertEquals("1.26.61.2", t.game().build());
    }

    @Test
    public void skipsGamesWithoutRelease() {
        SetupTarget t = Catalog.setupTarget(Collections.singletonList("26.60.*"), NONE, db(),
                Collections.singletonList(RELEASES.get(1)));
        assertEquals("26.60.4", t.loader());
        assertEquals("1.26.60.5", t.game().build());
        assertNull(Catalog.setupTarget(Collections.singletonList("26.60.*"), NONE, db(),
                Collections.singletonList(RELEASES.get(2))));
    }

    @Test
    public void everyGameRangeMustBeSatisfied() {
        SetupTarget t = Catalog.setupTarget(NONE, Arrays.asList(">=1.26.0", "<1.26.61"), null, RELEASES);
        assertEquals("1.26.60.5", t.game().build());
        assertNull(Catalog.setupTarget(NONE, Arrays.asList(">=1.26.61", "<1.26.61"), null, RELEASES));
        t = Catalog.setupTarget(Collections.singletonList("26.60.*"), Arrays.asList(">=1.26.0", "<1.26.61"), db(), RELEASES);
        assertEquals("1.26.60.5", t.game().build());
    }
}
