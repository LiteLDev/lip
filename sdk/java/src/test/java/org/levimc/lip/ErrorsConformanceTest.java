package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;

import java.lang.reflect.Field;
import java.lang.reflect.Modifier;
import java.util.Set;
import java.util.TreeSet;

/**
 * tests/sdk/conformance/sdk/errors.json (lip-sdk(3), "Errors"): {@link ErrorCodes} has an {@code ERR_*} constant for exactly
 * its codes, the fallback code matches, and no retired spelling is declared.
 */
public class ErrorsConformanceTest {
    private static final JsonObject ERRORS = Conformance.json("sdk/errors.json").getAsJsonObject();

    private static Set<String> codes() {
        Set<String> out = new TreeSet<>();
        for (JsonElement c : ERRORS.getAsJsonArray("codes")) out.add(c.getAsJsonObject().get("code").getAsString());
        return out;
    }

    private static Set<String> constants() throws IllegalAccessException {
        Set<String> out = new TreeSet<>();
        for (Field f : ErrorCodes.class.getFields()) {
            if (Modifier.isStatic(f.getModifiers()) && f.getType() == String.class && f.getName().startsWith("ERR_")) {
                String value = (String) f.get(null);
                assertEquals("the constant " + f.getName() + " is its code", f.getName(), value);
                out.add(value);
            }
        }
        return out;
    }

    @Test
    public void errorCodesHasExactlyTheCodes() throws Exception {
        // REQ-SDK-001, INV-SDK-001: the shared table fixes both the set and the fallback.
        assertEquals(codes(), constants());
        assertEquals(ErrorCodes.ERR_PKG_OPERATION_FAILED, ERRORS.get("fallback").getAsString());
    }

    @Test
    public void noRetiredSpellingIsAConstant() throws Exception {
        Set<String> constants = constants();
        // REQ-SDK-001, INV-SDK-001: only the replacements are canonical.
        for (String retired : ERRORS.getAsJsonObject("retired").keySet()) {
            assertFalse(retired, constants.contains(retired));
            assertTrue(retired + " is replaced by a code", codes().contains(
                    ERRORS.getAsJsonObject("retired").get(retired).getAsString()));
        }
    }
}
