package org.levimc.lip.serverfiles;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.fail;

import com.google.gson.JsonArray;
import com.google.gson.JsonParseException;

import org.junit.Test;

/** allowlist.json and permissions.json (lip-tui(1), "Configuration"); the cases of the C# SDK. */
public class PlayerListsTest {
    @Test
    public void addAndChangePlayers() {
        JsonArray allowlist = PlayerLists.parse(null);
        PlayerLists.allow(allowlist, "Steve", "");
        PlayerLists.allow(allowlist, "Alex", "123");
        assertEquals("[{\"ignoresPlayerLimit\":false,\"name\":\"Steve\"},"
                + "{\"ignoresPlayerLimit\":false,\"name\":\"Alex\",\"xuid\":\"123\"}]", allowlist.toString());

        JsonArray permissions = PlayerLists.parse("[{\"permission\": \"member\", \"xuid\": \"1\"}]");
        PlayerLists.setPermission(permissions, "1", "operator");
        PlayerLists.setPermission(permissions, "2", "visitor");
        assertEquals("[{\"permission\":\"operator\",\"xuid\":\"1\"},{\"permission\":\"visitor\",\"xuid\":\"2\"}]",
                permissions.toString());
        try {
            PlayerLists.setPermission(permissions, "1", "admin");
            fail();
        } catch (IllegalArgumentException expected) {
            // no such permission
        }
        try {
            PlayerLists.parse("{}");
            fail();
        } catch (JsonParseException expected) {
            // not an array
        }
    }

    @Test
    public void readsCommentsAndTrailingCommasAndWritesALineBreakAtTheEnd() {
        JsonArray list = PlayerLists.parse("﻿[ // players\n{\"name\": \"Steve\", \"xuid\": \"1\",},\n]");
        assertEquals("Steve", PlayerLists.text(list.get(0), "name"));
        assertEquals("", PlayerLists.text(list.get(0), "permission"));
        assertEquals("[\n  {\n    \"name\": \"Steve\",\n    \"xuid\": \"1\"\n  }\n]\n", PlayerLists.serialize(list));
    }
}
