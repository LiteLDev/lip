package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.levimc.lip.internal.pkgfile.StateFormatException;

import com.google.gson.JsonObject;
import com.google.gson.JsonParser;

import org.junit.Test;

import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.Collections;

/** The state file (protocol/state.json.5.scd). */
public class StateFileTest {
    private static final String STATE = """
            {
              "format": 4,
              "side": "server",
              "platform": "win-x64",
              "game": {"build": "1.21.50.07", "build_hint": "windows"},
              "packages": [
                {
                  "manifest": {"format": 4, "id": "github.com/a/b", "version": "1.0.0",
                               "x-levilauncher-read-from": "lip.toml",
                               "variants": {"": [{"side": "server", "platform": "win-x64"}]}},
                  "variant": "",
                  "explicit": true,
                  "ref": "github.com/a/b",
                  "commit": "0123456789abcdef0123456789abcdef01234567",
                  "files": ["mods/b/b.dll"],
                  "asset_data": {
                    "mcpack": {"packs": ["abc"]},
                    "mcworld": {"worlds": ["worlds/w"]}
                  },
                  "overrides": [{"path": "mods/x", "owner": "github.com/c/d",
                                 "backup": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
                                 "executable": true}]
                }
              ],
              "x-extra": {"kept": 1}
            }
            """;

    private static StateFile parse(String json) {
        return StateFile.parse(json.getBytes(StandardCharsets.UTF_8));
    }

    @Test
    public void readsAndWritesBackEveryMember() {
        StateFile state = parse(STATE);

        assertEquals(4, state.format());
        assertEquals("server", state.side());
        assertEquals("win-x64", state.platform());
        assertEquals("1.21.50.07", state.game().build());
        assertEquals("windows", state.game().buildHint());
        StatePackage p = state.packages().get(0);
        assertEquals("github.com/a/b", p.identity());
        assertEquals("1.0.0", p.manifest().version());
        assertEquals("", p.variant());
        assertTrue(p.explicit());
        assertEquals("0123456789abcdef0123456789abcdef01234567", p.commit());
        assertEquals(Arrays.asList("mods/b/b.dll"), p.files());
        assertNotNull(p.assetData());
        assertEquals(JsonParser.parseString("{\"packs\":[\"abc\"]}"), JsonParser.parseString(p.assetData().get("mcpack")));
        assertEquals(JsonParser.parseString("{\"worlds\":[\"worlds/w\"]}"), JsonParser.parseString(p.assetData().get("mcworld")));
        assertEquals("github.com/c/d", p.overrides().get(0).owner());
        assertEquals("mods/x", p.overrides().get(0).path());
        assertTrue(p.overrides().get(0).executable());
        assertNull(p.hooksConfirmed());
        assertEquals(JsonParser.parseString(STATE),
                JsonParser.parseString(new String(state.toJson(), StandardCharsets.UTF_8)));
    }

    @Test
    public void legacyWorldsNormalizesIntoAssetDataAndNeverEmitsTopLevelWorlds() {
        String legacy = """
                {
                  "format": 4,
                  "side": "server",
                  "platform": "win-x64",
                  "packages": [
                    {
                      "manifest": {"format": 4, "id": "github.com/a/b", "version": "1.0.0",
                                   "variants": {"": [{"side": "server", "platform": "win-x64"}]}},
                      "variant": "",
                      "explicit": true,
                      "ref": "github.com/a/b",
                      "files": ["mods/b/b.dll"],
                      "worlds": ["worlds/w1", "worlds/w2"]
                    }
                  ]
                }
                """;
        StateFile state = parse(legacy);
        StatePackage p = state.packages().get(0);
        assertNotNull(p.assetData());
        assertEquals(JsonParser.parseString("{\"worlds\":[\"worlds/w1\",\"worlds/w2\"]}"),
                JsonParser.parseString(p.assetData().get("mcworld")));

        JsonObject written = JsonParser.parseString(new String(state.toJson(), StandardCharsets.UTF_8)).getAsJsonObject();
        JsonObject pkg = written.getAsJsonArray("packages").get(0).getAsJsonObject();
        assertFalse("new writes must never emit top-level worlds", pkg.has("worlds"));
        assertTrue("new writes must emit asset_data", pkg.has("asset_data"));
        assertEquals(JsonParser.parseString("{\"worlds\":[\"worlds/w1\",\"worlds/w2\"]}"),
                pkg.getAsJsonObject("asset_data").get("mcworld"));
    }

    @Test
    public void existingAssetDataMcworldTakesPrecedenceOverLegacyWorlds() {
        String both = STATE.replace("\"files\": [\"mods/b/b.dll\"],",
                "\"files\": [\"mods/b/b.dll\"], \"worlds\": [\"worlds/legacy\"],");
        StateFile state = parse(both);
        StatePackage p = state.packages().get(0);
        assertEquals(JsonParser.parseString("{\"worlds\":[\"worlds/w\"]}"),
                JsonParser.parseString(p.assetData().get("mcworld")));
    }

    @Test
    public void keptPackageKeepsItsMembers() {
        StateFile state = parse(STATE);
        StateFile kept = state.with(Collections.singletonList(state.packages().get(0).kept(false, "file:///x")));

        String json = new String(kept.toJson(), StandardCharsets.UTF_8);

        assertTrue(json, json.contains("\"asset_data\""));
        assertTrue(json, json.contains("\"x-extra\""));
        assertTrue(json, json.contains("\"file:///x\""));
        assertFalse(kept.packages().get(0).explicit());
    }

    @Test
    public void invalidFilesAreRejected() {
        assertInvalid("{}", false);
        assertInvalid("{\"format\": 3, \"side\": \"server\", \"platform\": \"win-x64\", \"packages\": []}", true);
        assertInvalid("{\"format\": 4, \"side\": \"server\", \"platform\": \"win-x64\", \"packages\": [],"
                + " \"runtime\": \"x\"}", true);
        assertInvalid("{\"format\": 4, \"side\": \"server\", \"platform\": \"server\", \"packages\": []}", true);
        assertInvalid("{\"format\": 4, \"side\": \"other\", \"platform\": \"win-x64\", \"packages\": []}", false);
        assertInvalid("{\"format\": 4, \"side\": \"server\", \"platform\": \"\", \"packages\": []}", false);
        assertInvalid(STATE.replace("0123456789abcdef01234567\"", "X\""), false);
        assertInvalid(STATE.replace("\"explicit\": true,", ""), false);
        assertInvalid(STATE.replace("1.21.50.07", "1.21"), false);
        assertInvalid(STATE.replace("\"windows\"", "\"macos\""), false);
        assertInvalid(STATE.replace("{\"packs\": [\"abc\"]}", "[1, 2]"), false);
    }

    @Test
    public void gameIsOptionalAndItsHintDefaultsToEmpty() {
        StateFile none = parse(STATE.replace("\"game\": {\"build\": \"1.21.50.07\", \"build_hint\": \"windows\"},", ""));
        assertNull(none.game());
        StateFile bare = parse(STATE.replace(", \"build_hint\": \"windows\"", ""));
        assertEquals("", bare.game().buildHint());
    }

    private static void assertInvalid(String json, boolean otherFormat) {
        try {
            parse(json);
            fail("read " + json);
        } catch (StateFormatException e) {
            assertEquals(json, otherFormat, e.otherFormat);
        }
    }
}
