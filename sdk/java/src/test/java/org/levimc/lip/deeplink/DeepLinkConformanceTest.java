package org.levimc.lip.deeplink;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;

/** conformance/deeplink/cases.json: reading and writing links (lip-uri(7)). */
public class DeepLinkConformanceTest {
    private static JsonObject cases() {
        return Conformance.json("deeplink/cases.json").getAsJsonObject();
    }

    private static String str(JsonObject o, String key) {
        JsonElement v = o.get(key);
        return v == null || v.isJsonNull() ? null : v.getAsString();
    }

    @Test
    public void maxLength() {
        assertEquals(cases().get("maxLength").getAsInt(), DeepLink.MAX_LENGTH);
    }

    @Test
    public void readsTheValidLinks() throws Exception {
        int n = 0;
        for (JsonElement e : cases().getAsJsonArray("valid")) {
            JsonObject c = e.getAsJsonObject();
            String what = str(c, "description") + ": " + str(c, "uri");
            DeepLink l = DeepLink.parse(str(c, "uri"));
            assertEquals(what, "install", str(c, "action"));
            assertEquals(what, str(c, "modulePath"), l.modulePath);
            assertEquals(what, str(c, "version") == null ? "" : str(c, "version"), l.version);
            assertEquals(what, str(c, "variant"), l.variant);
            String side = str(c, "side");
            assertEquals(what, side != null, l.namesSide);
            // Without a side, a link names that of the program reading it: the client for the launchers.
            assertEquals(what, side == null ? DeepLink.SIDE_CLIENT : side, l.side);
            assertEquals(what, str(c, "packageArgument"), l.packageArgument());
            n++;
        }
        assertTrue(n > 0);
    }

    @Test
    public void rejectsTheInvalidLinks() {
        int n = 0;
        for (JsonElement e : cases().getAsJsonArray("invalid")) {
            JsonObject c = e.getAsJsonObject();
            try {
                DeepLink.parse(str(c, "uri"));
                fail("valid: " + str(c, "description") + ": " + str(c, "uri"));
            } catch (DeepLink.InvalidException expected) {
                n++;
            }
        }
        assertTrue(n > 0);
    }

    @Test
    public void writesTheCanonicalForm() throws Exception {
        int n = 0;
        for (JsonElement e : cases().getAsJsonArray("format")) {
            JsonObject c = e.getAsJsonObject();
            String what = str(c, "description");
            String uri = str(c, "uri");
            assertEquals(what, uri, DeepLink.format(str(c, "modulePath"), str(c, "version"), str(c, "variant"), str(c, "side")));
            DeepLink l = DeepLink.parse(uri);
            assertEquals(what, str(c, "modulePath"), l.modulePath);
            assertEquals(what, str(c, "version") == null ? "" : str(c, "version"), l.version);
            assertEquals(what, str(c, "variant"), l.variant);
            assertEquals(what, str(c, "side") != null, l.namesSide);
            assertEquals(what, uri, l.format());
            n++;
        }
        assertTrue(n > 0);
        assertFalse(DeepLink.format("github.com/a/b", "", "", null).contains("?"));
    }
}
