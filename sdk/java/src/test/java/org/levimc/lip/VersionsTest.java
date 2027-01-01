package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.internal.Versions;
import org.levimc.lip.internal.VersionsInternal;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.Map;

/** Game versions (lip-sdk(3), "Game versions") and the version helpers. */
public class VersionsTest {
    private static void parses(String build, String release, String patch) {
        GameVersion g = Lip.parseGameVersion(build);
        if (release == null) {
            assertNull(build, g);
            return;
        }
        assertEquals(build, release, g.release());
        assertEquals(build, patch, g.patch());
        assertEquals(build, build, g.build());
    }

    @Test
    public void parseGame() {
        // REQ-VER-001: normalize padded numbers, split at 1000 and reject non-builds.
        parses("1.21.90.03", "1.21.90", "1.21.90-patch.3");
        parses("1.21.130.4", "1.21.130", "1.21.130-patch.4");
        parses("1.21.50.07", "1.21.50", "1.21.50-patch.7");
        parses("01.021.050.007", "1.21.50", "1.21.50-patch.7");
        parses("1.26.0.0", "1.26.0", "1.26.0-patch.0");
        parses("v1.21.50.07", "1.21.50", "1.21.50-patch.7");
        parses("V1.21.50.07", "1.21.50", "1.21.50-patch.7");
        parses("1.21.50", "1.21.50", null);
        parses("1.21.999.5", "1.21.999", "1.21.999-patch.5");
        parses("1.21.13001.0", "1.21.130", "1.21.130-patch.1");
        parses("1.21.13010.3", "1.21.130", "1.21.130-patch.10");
        parses("1.21.1000.9", "1.21.10", "1.21.10-patch.0");
        parses("1.21.13001", "1.21.130", "1.21.130-patch.1");
        for (String no : new String[]{"1.21", "1.21.50.7.1", "1.21.x.1", "1..50.7", "1.21.+50.7", "1.21.50-patch.7",
                " 1.21.50.7", "vv1.21.50.7", "r1.21.50.7", "not-a-version", ""}) {
            parses(no, null, null);
        }
    }

    @Test
    public void parseGameConformance() {
        int n = 0;
        for (JsonElement e : Conformance.json("versions/game.json").getAsJsonObject().getAsJsonArray("parse")) {
            JsonObject c = e.getAsJsonObject();
            // REQ-VER-001, INV-SDK-001: both release and optional patch must match the shared fixture.
            parses(c.get("build").getAsString(), str(c.get("release")), str(c.get("patch")));
            n++;
        }
        assertTrue(n > 0);
    }

    static String str(JsonElement e) {
        return e == null || e.isJsonNull() ? null : e.getAsString();
    }

    @Test
    public void byVersionIsHighestFirstWithTheFirstBuild() {
        List<GameVersion> builds = Arrays.asList(Lip.parseGameVersion("1.21.50.07"), Lip.parseGameVersion("1.21.60.10"),
                Lip.parseGameVersion("1.21.50.7"), Lip.parseGameVersion("1.21.51.01"));
        Map<String, GameVersion> v = VersionsInternal.byVersion(builds);
        assertEquals(Arrays.asList("1.21.60", "1.21.60-patch.10", "1.21.51", "1.21.51-patch.1", "1.21.50",
                "1.21.50-patch.7"), new ArrayList<>(v.keySet()));
        assertEquals("1.21.50.07", v.get("1.21.50-patch.7").build());
    }

    @Test
    public void gameSatisfiesAndEquals() {
        assertTrue(Lip.parseGameVersion("1.21.132.1").satisfies(">=1.21.130 <1.21.140"));
        assertFalse(Lip.parseGameVersion("1.21.132.1").satisfies("1.21.132-patch.2"));
        assertTrue(Lip.parseGameVersion("1.21.132.2").satisfies("1.21.132-patch.2"));
        assertFalse(Versions.gameSatisfies(Lip.parseGameVersion("not a game"), "*"));
        assertTrue(Lip.gamesEqual("1.21.132.1", "v1.21.132.01"));
        assertFalse(Lip.gamesEqual("1.21.132.1", "1.21.132"));
    }

    @Test
    public void semver() {
        SemVer parsed = Lip.parseVersion("1.2.3-rc.1+build.4");
        assertNotNull(parsed);
        assertEquals(1L, parsed.major());
        assertEquals(2L, parsed.minor());
        assertEquals(3L, parsed.patch());
        assertEquals(Arrays.asList("rc", "1"), parsed.prerelease());
        assertEquals(Arrays.asList("build", "4"), parsed.build());
        assertNull(Lip.parseVersion("1.0"));
        assertNull(Lip.parseVersion("v1.0.0"));
        assertTrue(VersionsInternal.isValidRange(">=1.0.0 <2.0.0"));
        assertTrue(Lip.satisfies("1.2.3", "^1.2.0"));
        assertFalse(Lip.satisfies("2.0.0", "^1.2.0"));
        assertEquals(1, Lip.compareVersions("1.0.0", "1.0.0-rc.1"));
        assertEquals(0, Lip.compareVersions("v1.2", "1.2.0"));
        assertEquals(0, VersionsInternal.compareVersions("1.21.50.07", "1.21.50.7"));
        assertTrue(Lip.isPrerelease("1.0.0-rc.1"));
        assertTrue(Lip.isStable("1.0.0"));
    }

    @Test
    public void overlongBuild() {
        StringBuilder digits = new StringBuilder();
        for (int i = 0; i < 1100; i++) digits.append('1');
        String patch = "1.21.50." + digits, release = "1.21." + digits;
        assertNull(Lip.parseGameVersion(patch));
        assertNull(Lip.parseGameVersion(release));
        assertNull(Lip.parseGameVersion("v" + release + ".1"));
        List<GameVersion> builds = new ArrayList<>();
        builds.add(Lip.parseGameVersion(patch));
        builds.add(Lip.parseGameVersion("1.21.50.07"));
        Map<String, GameVersion> by = VersionsInternal.byVersion(builds);
        assertEquals(Arrays.asList("1.21.50", "1.21.50-patch.7"), new ArrayList<>(by.keySet()));
        assertFalse(Versions.gameSatisfies(Lip.parseGameVersion(patch), "*"));
        assertFalse(Lip.gamesEqual(patch, patch));
    }
}
