// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

import com.google.gson.JsonElement;
import com.google.gson.JsonPrimitive;

/**
 * Helpers for the JSON values a configuration file holds. A value is a Gson element: an object keeps its
 * members in order, a number is a {@link java.math.BigDecimal} or a {@code Long} (TOML integers).
 */
public final class JsonValues {
    private JsonValues() { throw new UnsupportedOperationException(); }

    /** Whether text is exactly one JSON number. */
    public static boolean validNumber(String text) { throw new UnsupportedOperationException(); }

    /** The number of a JSON number text; the caller checks {@link #validNumber} first. */
    public static JsonPrimitive number(String text) { throw new UnsupportedOperationException(); }

    /** The text of a number primitive. */
    public static String numberText(JsonPrimitive p) { throw new UnsupportedOperationException(); }

    /** Whether two values are the same JSON value: objects with equal members in any order, arrays in order. */
    public static boolean equal(JsonElement a, JsonElement b) { throw new UnsupportedOperationException(); }
}
