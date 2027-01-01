package org.levimc.lip.internal.engine;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.internal.SourceChecks;

import java.util.Arrays;
import java.util.Collections;

/** The client game github.com/LiteLDev/minecraft (lip-package(7), "The client game"). */
public class ClientGameTest {
    @Test
    public void namesTheClientGameCaseInsensitivelyAndTheGameDependencyWithoutAVariant() {
        assertTrue(SourceChecks.isClientGame("github.com/LiteLDev/minecraft"));
        assertTrue(SourceChecks.isClientGame("GitHub.com/liteldev/MINECRAFT"));
        assertFalse(SourceChecks.isClientGame("github.com/LiteLDev/LeviLamina"));
        assertFalse(SourceChecks.isClientGame("github.com/LiteLDev/minecraft-tools"));
        assertTrue(SourceChecks.isGameDependencyKey("github.com/LiteLDev/minecraft#client"));
        assertTrue(SourceChecks.isClientGameDependency("github.com/liteldev/minecraft"));
        assertFalse(SourceChecks.isClientGameDependency("github.com/LiteLDev/minecraft#client"));
    }

    @Test
    public void aBuildIsTheVersionsOfTheServer() {
        assertEquals(Arrays.asList("1.21.132", "1.21.132-patch.1"), SourceChecks.clientGameVersions("1.21.132.1"));
        assertEquals(Arrays.asList("1.21.132", "1.21.132-patch.1"), SourceChecks.clientGameVersions("1.21.132.01"));
        assertEquals(Collections.singletonList("1.26.60"), SourceChecks.clientGameVersions("1.26.60"));
        assertTrue(SourceChecks.clientGameVersions("1.21").isEmpty());
        assertTrue(SourceChecks.clientGameVersions("1.21.x.1").isEmpty());
        assertTrue(SourceChecks.clientGameVersions(null).isEmpty());
    }

    @Test
    public void theGameSatisfiesARangeWhenOneOfItsVersionsDoes() {
        assertTrue(SourceChecks.clientGameSatisfies("1.21.132.1", ">=1.21.130 <1.22.0"));
        assertTrue(SourceChecks.clientGameSatisfies("1.21.132.1", "1.21.132"));
        assertTrue(SourceChecks.clientGameSatisfies("1.21.132.1", "1.21.132-patch.1"));
        assertTrue(SourceChecks.clientGameSatisfies("1.21.132.1", "1.21.*"));
        assertFalse(SourceChecks.clientGameSatisfies("1.21.132.1", "1.21.132-patch.2"));
        assertFalse(SourceChecks.clientGameSatisfies("1.21.120.2", ">=1.21.130"));
        assertFalse(SourceChecks.clientGameSatisfies("1.21.132.1", "not a range"));
        assertFalse(SourceChecks.clientGameSatisfies("", "*"));
    }

    @Test
    public void aThirdNumberOf1000OrMorePacksThePatch() {
        assertEquals(Arrays.asList("1.21.130", "1.21.130-patch.1"), SourceChecks.clientGameVersions("1.21.13001.0"));
        assertEquals(Arrays.asList("1.21.130", "1.21.130-patch.1"), SourceChecks.clientGameVersions("1.21.13001"));
        assertEquals(Arrays.asList("1.21.130", "1.21.130-patch.10"), SourceChecks.clientGameVersions("1.21.13010.7"));
        assertEquals(Arrays.asList("1.21.999", "1.21.999-patch.3"), SourceChecks.clientGameVersions("1.21.999.3"));
    }

    @Test
    public void satisfiesAsTheSharedFixtureSays() {
        int n = 0;
        for (JsonElement e : Conformance.json("catalog/clientgame.json").getAsJsonObject().getAsJsonArray("cases")) {
            JsonObject c = e.getAsJsonObject();
            String game = c.get("game").getAsString(), range = c.get("range").getAsString();
            assertEquals(c.get("description").getAsString() + ": " + game + " " + range, c.get("satisfies").getAsBoolean(),
                    SourceChecks.clientGameSatisfies(game, range));
            n++;
        }
        assertTrue(n >= 19);
    }
}
