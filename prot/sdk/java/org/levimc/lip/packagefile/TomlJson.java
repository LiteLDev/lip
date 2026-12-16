// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;

/**
 * TOML files (prot/lip-protocol.7.scd, "Files"): reading one as the JSON value it represents, as lip reads it, and
 * writing a JSON object as TOML, as lip writes it.
 *
 * <p>Reading: TOML 1.0, with what lip's reader takes of TOML 1.1 ({@code \e} and {@code \xHH} escapes, inline tables
 * over several lines with a trailing comma). A table is an object, an array an array, a string a string, an integer
 * a number (a long), a float a number (the shortest decimal that reads back as its double), a boolean a boolean. A
 * date-time, a date, a time, inf, nan, a table or an array nested 64 levels deep and U+FFFD are not valid. The bytes
 * are UTF-8 (a byte order mark of UTF-8, UTF-16 or UTF-32 selects that encoding). Failures are
 * {@link TomlFormatException}.
 *
 * <p>Writing: a document that reads back as the same value, ending with a line break. Members that are scalars,
 * arrays without tables or empty objects come first as {@code key = value}; then each non-empty object as a
 * {@code [table]} (without a header of its own when all its members have one); then each array of objects, at least
 * one of which holds a non-empty object or an array with an object, as an {@code [[array of tables]]}. Any other
 * object is written inline. Keys are bare when they can be, otherwise basic strings. TOML holds no null: writing one
 * is an {@link IllegalArgumentException}.
 */
public final class TomlJson {
    private TomlJson() { throw new UnsupportedOperationException(); }

    /** Reads a TOML file (see the class comment). */
    public static JsonObject parse(byte[] data) { throw new UnsupportedOperationException(); }

    /** Reads the text of a TOML file, decoded already. */
    public static JsonObject parse(String text) { throw new UnsupportedOperationException(); }

    /** {@link #serialize} as UTF-8 without a byte order mark. */
    public static byte[] serializeToUtf8Bytes(JsonObject o) { throw new UnsupportedOperationException(); }

    /** Writes an object as a whole TOML document. */
    public static String serialize(JsonObject o) { throw new UnsupportedOperationException(); }
}
