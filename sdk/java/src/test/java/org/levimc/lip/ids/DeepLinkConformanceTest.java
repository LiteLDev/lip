package org.levimc.lip.ids;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.Conformance;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

/** tests/sdk/conformance/deeplink/cases.json: reading and writing links (lip-uri(7)). */
public class DeepLinkConformanceTest {
    private static JsonObject cases() {
        return Conformance.json("deeplink/cases.json").getAsJsonObject();
    }

    private static String str(JsonObject o, String key) {
        JsonElement v = o.get(key);
        return v == null || v.isJsonNull() ? null : v.getAsString();
    }

    @Test
    public void readsTheValidLinks() throws Exception {
        int n = 0;
        for (JsonElement e : cases().getAsJsonArray("valid")) {
            JsonObject c = e.getAsJsonObject();
            String what = str(c, "description") + ": " + str(c, "uri");
            DeepLink l = Ids.parseLink(str(c, "uri"));
            // REQ-URI-001, INV-SDK-001: reading preserves the tuple regardless of query order.
            assertEquals(what, str(c, "action"), l.action());
            assertEquals(what, str(c, "modulePath"), l.modulePath());
            assertEquals(what, str(c, "version") == null ? "" : str(c, "version"), l.version());
            assertEquals(what, str(c, "variant"), l.variant());
            String side = str(c, "side");
            assertEquals(what, side == null ? "" : side, l.side());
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
                Ids.parseLink(str(c, "uri"));
                fail("valid: " + str(c, "description") + ": " + str(c, "uri"));
            } catch (LipException expected) {
                // REQ-URI-001, INV-SDK-001: invalid links include leading and trailing whitespace.
                assertEquals(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, expected.code());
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
            DeepLink input = new DeepLink("install", str(c, "modulePath"), str(c, "version"), str(c, "variant"), str(c, "side"));
            // REQ-URI-001, INV-SDK-001: exact canonical query order and encoding.
            String formatted = Ids.formatLink(input);
            assertEquals(what, uri, formatted);
            // INV-URI-001: parse the SDK's output, then check every field and reformat.
            DeepLink l = Ids.parseLink(formatted);
            assertEquals(what, input.action(), l.action());
            assertEquals(what, str(c, "modulePath"), l.modulePath());
            assertEquals(what, str(c, "version") == null ? "" : str(c, "version"), l.version());
            assertEquals(what, str(c, "variant"), l.variant());
            assertEquals(what, str(c, "side") == null ? "" : str(c, "side"), l.side());
            assertEquals(what, uri, Ids.formatLink(l));
            n++;
        }
        assertTrue(n > 0);
        assertFalse(Ids.formatLink(new DeepLink("install", "github.com/a/b", "", "", "")).contains("?"));
    }
}
