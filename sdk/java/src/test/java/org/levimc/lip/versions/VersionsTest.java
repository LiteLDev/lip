package org.levimc.lip.versions;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.Map;

/** Game versions (lip-sdk(3), "Game versions") and the version helpers. */
public class VersionsTest {
    private static void parses(String build, String release, String patch) {
        GameVersion g = Versions.parseGame(build);
        if (release == null) {
            assertNull(build, g);
            return;
        }
        assertEquals(build, release, g.release);
        assertEquals(build, patch, g.patch);
        assertEquals(build, build, g.build);
    }

    @Test
    public void parseGame() {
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
                " 1.21.50.7", "vv1.21.50.7", "r1.21.50.7", ""}) {
            parses(no, null, null);
        }
    }

    /** conformance/versions/game.json, "parse", once the fixture is in the tree. */
    @Test
    public void parseGameConformance() {
        if (!Conformance.file("versions/game.json").isFile()) return;
        int n = 0;
        for (JsonElement e : Conformance.json("versions/game.json").getAsJsonObject().getAsJsonArray("parse")) {
            JsonObject c = e.getAsJsonObject();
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
        List<GameVersion> builds = Arrays.asList(Versions.parseGame("1.21.50.07"), Versions.parseGame("1.21.60.10"),
                Versions.parseGame("1.21.50.7"), Versions.parseGame("1.21.51.01"));
        Map<String, GameVersion> v = Versions.byVersion(builds);
        assertEquals(Arrays.asList("1.21.60", "1.21.60-patch.10", "1.21.51", "1.21.51-patch.1", "1.21.50",
                "1.21.50-patch.7"), new ArrayList<>(v.keySet()));
        assertEquals("1.21.50.07", v.get("1.21.50-patch.7").build);
    }

    @Test
    public void gameSatisfiesAndEquals() {
        assertTrue(Versions.gameSatisfies("1.21.132.1", ">=1.21.130 <1.21.140"));
        assertFalse(Versions.gameSatisfies("1.21.132.1", "1.21.132-patch.2"));
        assertTrue(Versions.gameSatisfies("1.21.132.2", "1.21.132-patch.2"));
        assertFalse(Versions.gameSatisfies("not a game", "*"));
        assertTrue(Versions.gamesEqual("1.21.132.1", "v1.21.132.01"));
        assertFalse(Versions.gamesEqual("1.21.132.1", "1.21.132"));
    }

    @Test
    public void semver() {
        assertTrue(Versions.isValid("1.0.0-rc.1"));
        assertFalse(Versions.isValid("1.0"));
        assertTrue(Versions.isValidRange(">=1.0.0 <2.0.0"));
        assertTrue(Versions.satisfies("1.2.3", "^1.2.0"));
        assertFalse(Versions.satisfies("2.0.0", "^1.2.0"));
        assertEquals(1, Versions.compare("1.0.0", "1.0.0-rc.1"));
        assertEquals(0, Versions.compare("v1.2", "1.2.0"));
        assertEquals(0, Versions.compareVersions("1.21.50.07", "1.21.50.7"));
        assertTrue(Versions.isPrerelease("1.0.0-rc.1"));
        assertTrue(Versions.isStable("1.0.0"));
    }

    /** A build whose release or patch is longer than SemVer reads is not a build, and byVersion leaves it out. */
    @Test
    public void overlongBuild() {
        StringBuilder digits = new StringBuilder();
        for (int i = 0; i < 1100; i++) digits.append('1');
        String patch = "1.21.50." + digits, release = "1.21." + digits;
        org.junit.Assert.assertNull(Versions.parseGame(patch));
        org.junit.Assert.assertNull(Versions.parseGame(release));
        org.junit.Assert.assertNull(Versions.parseGame("v" + release + ".1"));
        java.util.List<GameVersion> builds = new java.util.ArrayList<>();
        builds.add(Versions.parseGame(patch));
        builds.add(Versions.parseGame("1.21.50.07"));
        java.util.Map<String, GameVersion> by = Versions.byVersion(builds);
        org.junit.Assert.assertEquals(java.util.Arrays.asList("1.21.50", "1.21.50-patch.7"), new java.util.ArrayList<>(by.keySet()));
        org.junit.Assert.assertFalse(Versions.gameSatisfies(patch, "*"));
        org.junit.Assert.assertFalse(Versions.gamesEqual(patch, patch));
    }
}
