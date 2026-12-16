// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

import com.google.gson.JsonElement;

/**
 * Reads, checks and writes the configuration files of one installed mod, as lip does (prot/lip-tui.1.scd,
 * "Configuration"), with an optional JSON Schema that describes and checks them.
 */
public final class ModConfigService {
    private ModConfigService() { throw new UnsupportedOperationException(); }

    /** A configuration file as the editor shows it. */
    public static final class ReadResult {
        public ReadResult() { throw new UnsupportedOperationException(); }

        public String format() { throw new UnsupportedOperationException(); }

        /** The value; null when the file cannot be parsed, which is then only shown (see {@link #text()}). */
        public JsonElement value() { throw new UnsupportedOperationException(); }

        /** Why the file cannot be parsed. */
        public String parseError() { throw new UnsupportedOperationException(); }

        /** The text of a file that cannot be parsed. */
        public String text() { throw new UnsupportedOperationException(); }

        /** The schema reference of the file, null without a schema. */
        public String schemaRef() { throw new UnsupportedOperationException(); }

        /** Whether {@link #schemaRef()} is the member or the key {@code $schema}, which is not to be edited. */
        public boolean schemaMember() { throw new UnsupportedOperationException(); }

        /** Why the schema is not used. */
        public String schemaError() { throw new UnsupportedOperationException(); }

        public Report report() { throw new UnsupportedOperationException(); }
    }

    /** The result of a change. */
    public static final class CheckResult {
        public CheckResult() { throw new UnsupportedOperationException(); }

        /** Why the change is not taken, in English; null when it is. */
        public String reason() { throw new UnsupportedOperationException(); }

        /** Whether it is not taken because TOML holds no null. */
        public boolean nullRejected() { throw new UnsupportedOperationException(); }

        public Report report() { throw new UnsupportedOperationException(); }
    }

    /** Bounds the files that are read. */
    public static final int MAX_FILE_SIZE = 8388608;

    /**
     * Reads a configuration file of the mod and loads its schema. A file that cannot be parsed is returned with
     * its text and the reason, to be shown and not written. A schema that cannot be used does not fail the read:
     * the file is edited as without one, and {@code schemaError} says why.
     */
    public ReadResult read(String rel) throws ConfigException { throw new UnsupportedOperationException(); }

    /**
     * Checks a change of the value of a file, from {@code before} to {@code after}, whose location is the JSON
     * Pointer of the value that changed (of the array or the object, for a value added to it or removed from it).
     * The change is not taken when, with it, the validation gives an error at the location or below it that it
     * does not give without it.
     */
    public CheckResult check(String rel, JsonElement before, JsonElement after, String location) throws ConfigException { throw new UnsupportedOperationException(); }

    /**
     * Writes the value of a configuration file, atomically, after keeping the file as {@code <name>.backup}. A JSON
     * file is written as a JSON file, which holds no comments. A TOML file keeps its comments, and changes only
     * where the value differs ({@code TomlEditor}).
     */
    public void save(String rel, JsonElement value) throws ConfigException { throw new UnsupportedOperationException(); }
}
