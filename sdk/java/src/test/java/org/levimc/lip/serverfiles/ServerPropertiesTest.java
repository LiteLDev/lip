package org.levimc.lip.serverfiles;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNotEquals;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Test;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;

/** server.properties (lip-tui(1), "Configuration"), with the file of BDS 1.26.63.1; the cases of the C# SDK. */
public class ServerPropertiesTest {
    // Kept with LF line breaks in the repository; the server ships it with CRLF.
    private static final String LF = read().replace("\r\n", "\n");
    private static final String CRLF = LF.replace("\n", "\r\n");

    private static String read() {
        try (InputStream in = ServerPropertiesTest.class.getClassLoader().getResourceAsStream("serverfiles/server.properties")) {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[4096];
            for (int n; (n = in.read(buf)) > 0; ) out.write(buf, 0, n);
            return new String(out.toByteArray(), StandardCharsets.UTF_8);
        } catch (Exception e) {
            throw new IllegalStateException(e);
        }
    }

    @Test
    public void parseTheFileOfTheServerReadsEachActiveProperty() {
        ServerProperties properties = ServerProperties.parse(CRLF);
        assertEquals("Dedicated Server", properties.find("server-name").value());
        assertEquals("survival", properties.find("gamemode").value());
        assertEquals("", properties.find("level-seed").value());
        // Commented out, so not a property.
        assertNull(properties.find("server-ip"));
        assertNull(properties.find("# server-ip"));
        for (ServerProperty p : properties.properties()) assertFalse(p.key(), p.key().contains("#"));
        assertEquals(Arrays.asList("Sets the game mode for new players.",
                "Allowed values: \"survival\", \"creative\", or \"adventure\""), properties.find("gamemode").comment());
    }

    @Test
    public void typeComesFromTheAllowedValues() {
        ServerProperties properties = ServerProperties.parse(LF);
        Object[][] cases = {
            {"allow-cheats", PropertyType.Kind.BOOLEAN},
            {"gamemode", PropertyType.Kind.CHOICE},
            {"difficulty", PropertyType.Kind.CHOICE},
            {"default-player-permission-level", PropertyType.Kind.CHOICE},
            {"max-players", PropertyType.Kind.INTEGER},
            {"server-port", PropertyType.Kind.INTEGER},
            {"compression-threshold", PropertyType.Kind.INTEGER},
            {"server-name", PropertyType.Kind.TEXT},
            {"level-seed", PropertyType.Kind.TEXT},
            {"persistent-ticking-area-max-count", PropertyType.Kind.TEXT},
            {"server-build-radius-ratio", PropertyType.Kind.TEXT},
            {"player-movement-action-direction-threshold", PropertyType.Kind.TEXT},
        };
        for (Object[] c : cases) assertEquals((String) c[0], c[1], properties.find((String) c[0]).type().kind());
    }

    @Test
    public void typeOfAChoiceAndARangeHoldsThem() {
        ServerProperties properties = ServerProperties.parse(LF);
        assertEquals(Arrays.asList("survival", "creative", "adventure"), properties.find("gamemode").type().choices());
        PropertyType port = properties.find("server-port").type();
        assertEquals(Long.valueOf(1), port.min());
        assertEquals(Long.valueOf(65535), port.max());
        assertNotNull(port.check("0"));
        assertNotNull(port.check("x"));
        assertNull(port.check("19132"));
        assertNotNull(properties.find("gamemode").type().check("hardcore"));
        assertEquals(Long.valueOf(0), properties.find("player-idle-timeout").type().min());
    }

    /**
     * The numbers that the properties of the file of the server take, as their "Allowed values:" lines say: a positive
     * integer is not 0, "equal to 5 or greater" is not 4, a non-negative integer may be 0, and a range has both ends.
     */
    @Test
    public void checkOfANumberFollowsTheAllowedValues() throws Exception {
        Object[][] cases = {
            {"max-players", "1", true}, {"max-players", "30", true}, {"max-players", "0", false},
            {"max-players", "-1", false}, {"max-players", "ten", false}, {"max-players", "1.5", false},
            // "If set to 0 or removed then it will use as many as possible."
            {"max-threads", "1", true}, {"max-threads", "0", true}, {"max-threads", "-8", false},
            {"view-distance", "5", true}, {"view-distance", "32", true}, {"view-distance", "4", false},
            {"view-distance", "0", false}, {"view-distance", "-5", false},
            {"player-idle-timeout", "0", true}, {"player-idle-timeout", "-1", false},
            {"tick-distance", "4", true}, {"tick-distance", "12", true}, {"tick-distance", "3", false},
            {"tick-distance", "13", false},
            {"server-port", "65535", true}, {"server-port", "65536", false},
            {"compression-threshold", "0", true}, {"compression-threshold", "-1", false},
        };
        for (Object[] c : cases) {
            String key = (String) c[0], value = (String) c[1], name = key + "=" + value;
            boolean allowed = (Boolean) c[2];
            ServerProperties properties = ServerProperties.parse(LF);
            PropertyType type = properties.find(key).type();
            assertEquals(name, PropertyType.Kind.INTEGER, type.kind());
            assertEquals(name, allowed, type.check(value) == null);
            if (allowed) {
                properties.set(key, value);
            } else {
                try {
                    properties.set(key, value);
                    fail(name);
                } catch (LipException expected) {
                    assertEquals(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, expected.code());
                }
            }
        }
    }

    @Test
    public void typeOfAnIntegerHasTheBoundsThatTheAllowedValuesName() {
        Object[][] cases = {
            {"Any positive integer", 1L, null},
            {"Any positive integer.", 1L, null},
            {"Positive integer equal to 5 or greater.", 5L, null},
            {"Any non-negative integer.", 0L, null},
            {"Any positive integer, or 0 to disable limits", 0L, null},
            {"An integer of at least 3", 3L, null},
            {"A positive integer no greater than 2147483647", 1L, 2147483647L},
            {"Any integer", null, null},
            {"An integer no greater than 8", null, 8L},
            // A bound that is no number of the type bounds nothing.
            {"An integer of at least 99999999999999999999", null, null},
            {"Integers in the range [4, 12]", 4L, 12L},
            {"0-65535", 0L, 65535L},
        };
        for (Object[] c : cases) {
            PropertyType type = ServerProperties.parse("x=1\n# Allowed values: " + c[0] + "\n").find("x").type();
            assertEquals((String) c[0], PropertyType.Kind.INTEGER, type.kind());
            assertEquals((String) c[0], c[1], type.min());
            assertEquals((String) c[0], c[2], type.max());
        }
    }

    /** A positive integer may be 0 when another line of the comment says what 0 does. */
    @Test
    public void typeOfAPositiveIntegerWhoseCommentSaysWhatZeroDoesMayBeZero() {
        ServerProperties properties = ServerProperties.parse(
                "threads=8\n# If set to 0 or removed then it will use as many as possible.\n"
                        + "# Allowed values: Any positive integer.\n"
                        + "players=10\n# The maximum number of players.\n# Allowed values: Any positive integer\n");
        assertEquals(Long.valueOf(0), properties.find("threads").type().min());
        assertEquals(Long.valueOf(1), properties.find("players").type().min());
    }

    @Test
    public void serializeChangesOnlyTheLinesOfTheChangedProperties() throws Exception {
        for (boolean crlf : new boolean[] {false, true}) {
            String text = crlf ? CRLF : LF;
            ServerProperties properties = ServerProperties.parse(text);
            properties.set("gamemode", "creative");
            properties.set("max-players", "20");
            properties.set("level-seed", "42");
            String written = properties.serialize();
            String newline = crlf ? "\r\n" : "\n";
            String[] before = text.split(newline, -1), after = written.split(newline, -1);
            assertEquals(before.length, after.length);
            List<String> changed = new ArrayList<>();
            for (int i = 0; i < before.length; i++) if (!before[i].equals(after[i])) changed.add(before[i] + " -> " + after[i]);
            assertEquals(Arrays.asList("gamemode=survival -> gamemode=creative", "max-players=10 -> max-players=20",
                    "level-seed= -> level-seed=42"), changed);
        }
    }

    @Test
    public void serializeUnchangedIsTheFile() throws Exception {
        String text = "﻿a = 1\r\n# about a\n\nb=x=y";
        ServerProperties properties = ServerProperties.parse(text);
        assertEquals(text, properties.serialize());
        assertEquals("x=y", properties.find("b").value());
        assertEquals("a", properties.find("a").key());

        properties.set("a", "2");
        properties.set("b", "z");
        assertNotEquals(properties.find("b").value(), properties.find("b").original());
        assertTrue(properties.changed());
        assertEquals("﻿a =2\r\n# about a\n\nb=z", properties.serialize());
        ServerProperties.reset(properties.find("b"));
        assertEquals("x=y", properties.find("b").value());
    }

    @Test
    public void setAValueNotOfTheTypeThrows() {
        ServerProperties properties = ServerProperties.parse(LF);
        for (String[] c : new String[][] {{"allow-cheats", "yes"}, {"max-players", "ten"}, {"no-such-key", "1"}}) {
            try {
                properties.set(c[0], c[1]);
                fail(c[0]);
                } catch (LipException expected) {
                    assertEquals(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, expected.code());
                }
        }
        assertFalse(properties.changed());
    }
}
