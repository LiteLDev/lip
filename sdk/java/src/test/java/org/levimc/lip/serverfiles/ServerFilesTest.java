package org.levimc.lip.serverfiles;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.fail;

import java.util.Arrays;

import org.junit.Test;
import org.levimc.lip.LipException;

/** The operations of the module serverfiles (lip-sdk(3), "serverfiles"). */
public class ServerFilesTest {
    @Test
    public void readsPropertiesWithTheirTypes() {
        ServerProperties p = ServerFiles.parseProperties("server-name=Dedicated Server\ngamemode=survival\n");
        assertEquals("survival", p.get("gamemode"));
        assertNull(p.get("difficulty"));
        PropertyType gamemode = null, port = null, cheats = null;
        for (PropertyType t : ServerFiles.PROPERTIES) {
            if (t.key().equals("gamemode")) gamemode = t;
            if (t.key().equals("server-port")) port = t;
            if (t.key().equals("allow-cheats")) cheats = t;
        }
        assertEquals("enum", gamemode.type());
        assertEquals(Arrays.asList("survival", "creative", "adventure"), gamemode.values());
        assertEquals("int", port.type());
        assertEquals(Long.valueOf(65535), port.max());
        assertEquals("bool", cheats.type());
        assertEquals("string", PropertyType.TEXT.type());
    }

    @Test
    public void addsAndRemovesPlayers() throws LipException {
        String allow = ServerFiles.addPlayer(null, ServerFiles.ALLOWLIST, new Player("Steve", "1", null));
        allow = ServerFiles.addPlayer(allow, ServerFiles.ALLOWLIST, new Player("steve", "2", null));
        allow = ServerFiles.addPlayer(allow, ServerFiles.ALLOWLIST, new Player("Alex", null, null));
        assertEquals(Arrays.asList("steve", "Alex"), names(allow, "name"));
        assertEquals(Arrays.asList("Alex"), names(ServerFiles.removePlayer(allow, ServerFiles.ALLOWLIST, "STEVE"), "name"));

        String perms = ServerFiles.addPlayer("[]", ServerFiles.PERMISSIONS, new Player("Steve", "1", "operator"));
        perms = ServerFiles.addPlayer(perms, ServerFiles.PERMISSIONS, new Player("Alex", "2", null));
        assertEquals(Arrays.asList("operator", "member"), names(perms, "permission"));
        assertEquals(Arrays.asList("2"), names(ServerFiles.removePlayer(perms, ServerFiles.PERMISSIONS, "1"), "xuid"));
        for (String name : new String[] {null, ""}) {
            try {
                ServerFiles.removePlayer(perms, ServerFiles.PERMISSIONS, name);
                fail();
            } catch (LipException e) {
                assertEquals("ERR_PKG_INVALID_ARGUMENT", e.code());
            }
        }
        String folded = ServerFiles.addPlayer("[]", ServerFiles.ALLOWLIST, new Player("\u00c4rger", null, null));
        folded = ServerFiles.addPlayer(folded, ServerFiles.ALLOWLIST, new Player("\u00e4rger", null, null));
        assertEquals("only A-Z and a-z are folded", 2, names(folded, "name").size());
    }

    @Test
    public void refusesWhatIsNotAListOrAPlayer() {
        String[][] cases = {
                {"{}", ServerFiles.ALLOWLIST, "Steve", "1", null, "ERR_JSON_PARSE"},
                {"[]", "ops", "Steve", "1", null, "ERR_PKG_INVALID_ARGUMENT"},
                {"[]", ServerFiles.ALLOWLIST, "", "1", null, "ERR_PKG_INVALID_ARGUMENT"},
                {"[]", ServerFiles.PERMISSIONS, "Steve", null, null, "ERR_PKG_INVALID_ARGUMENT"},
                {"[]", ServerFiles.PERMISSIONS, "Steve", "1", "admin", "ERR_PKG_INVALID_ARGUMENT"},
        };
        for (String[] c : cases) {
            try {
                ServerFiles.addPlayer(c[0], c[1], new Player(c[2], c[3], c[4]));
                fail(Arrays.toString(c));
            } catch (LipException e) {
                assertEquals(Arrays.toString(c), c[5], e.code());
            }
        }
    }

    private static java.util.List<String> names(String text, String member) {
        java.util.List<String> out = new java.util.ArrayList<>();
        for (com.google.gson.JsonElement e : PlayerLists.parse(text)) out.add(PlayerLists.text(e, member));
        return out;
    }
}
