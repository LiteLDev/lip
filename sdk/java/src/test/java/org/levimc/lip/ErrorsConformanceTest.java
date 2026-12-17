package org.levimc.lip;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.junit.Test;
import org.levimc.lip.engine.PackageException;

import java.lang.reflect.Field;
import java.lang.reflect.Modifier;
import java.util.Set;
import java.util.TreeSet;

/**
 * conformance/sdk/errors.json (lip-sdk(3), "Errors"): {@link LipException} has an {@code ERR_*} constant for exactly
 * its codes, the engine reports only them, a failure no other code names has the fallback code, and no retired
 * spelling is reported.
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
        for (Field f : LipException.class.getFields()) {
            if (Modifier.isStatic(f.getModifiers()) && f.getType() == String.class && f.getName().startsWith("ERR_")) {
                String value = (String) f.get(null);
                assertEquals("the constant " + f.getName() + " is its code", f.getName(), value);
                out.add(value);
            }
        }
        return out;
    }

    @Test
    public void lipExceptionHasExactlyTheCodes() throws Exception {
        assertEquals(codes(), constants());
    }

    @Test
    public void theEngineReportsOnlyTheCodes() {
        Set<String> codes = codes();
        for (PackageException.Kind k : PackageException.Kind.values()) {
            assertTrue(k + " -> " + PackageException.code(k), codes.contains(PackageException.code(k)));
        }
        assertEquals(ERRORS.get("fallback").getAsString(), PackageException.code(PackageException.Kind.IO));
        assertEquals(LipException.ERR_PKG_OPERATION_FAILED, ERRORS.get("fallback").getAsString());
    }

    @Test
    public void noRetiredSpellingIsAConstant() throws Exception {
        Set<String> constants = constants();
        for (String retired : ERRORS.getAsJsonObject("retired").keySet()) {
            assertFalse(retired, constants.contains(retired));
            assertTrue(retired + " is replaced by a code", codes().contains(
                    ERRORS.getAsJsonObject("retired").get(retired).getAsString()));
        }
    }
}
