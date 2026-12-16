package org.levimc.lip.packagefile;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonParser;

import org.junit.Test;

import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.Collections;

/** The state file (prot/state.json.5.scd). */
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
                  "overrides": [{"path": "mods/x", "owner": "github.com/c/d",
                                 "backup": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
                                 "executable": true}],
                  "worlds": ["worlds/w"]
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
        assertEquals("github.com/c/d", p.overrides().get(0).owner());
        assertEquals("mods/x", p.overrides().get(0).path());
        assertTrue(p.overrides().get(0).executable());
        assertNull(p.hooksConfirmed());
        assertEquals(JsonParser.parseString(STATE),
                JsonParser.parseString(new String(state.toJson(), StandardCharsets.UTF_8)));
    }

    @Test
    public void keptPackageKeepsItsMembers() {
        StateFile state = parse(STATE);
        StateFile kept = state.with(Collections.singletonList(state.packages().get(0).kept(false, "file:///x")));

        String json = new String(kept.toJson(), StandardCharsets.UTF_8);

        assertTrue(json, json.contains("\"worlds\""));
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
