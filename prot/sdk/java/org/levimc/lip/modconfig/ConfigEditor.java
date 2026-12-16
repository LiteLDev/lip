// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

import java.util.List;

import com.google.gson.JsonElement;

/**
 * The state of one configuration file being edited as a tree: the value, the report of its validation, and the
 * edits (change a value, add or remove a member or an element). An edit is taken only when it adds no validation
 * error at the place it changes or below it (errors the file already had do not stop an edit), and TOML takes no
 * null. A place is the list of member names and indexes from the root to the value.
 */
public final class ConfigEditor {
    /** What became of an edit. */
    public static final class Outcome {
        private Outcome() { throw new UnsupportedOperationException(); }

        public boolean taken() { throw new UnsupportedOperationException(); }

        /** Why not, in English, from the schema; null when taken, or when {@link #problem()} says why. */
        public String reason() { throw new UnsupportedOperationException(); }

        public Problem problem() { throw new UnsupportedOperationException(); }

        /** The name of a member that exists, for {@link Problem#EXISTS}. */
        public String name() { throw new UnsupportedOperationException(); }
    }

    public enum Problem {
        READ_ONLY,
        TOML_NULL,
        EXISTS,
        EMPTY_NAME,
        SCHEMA,
        FAILED;
    }

    /** For a file that was read and parsed. */
    public ConfigEditor(ModConfigService service, String rel, ModConfigService.ReadResult read) { throw new UnsupportedOperationException(); }

    public JsonElement root() { throw new UnsupportedOperationException(); }

    public Report report() { throw new UnsupportedOperationException(); }

    public boolean isDirty() { throw new UnsupportedOperationException(); }

    public boolean isToml() { throw new UnsupportedOperationException(); }

    /** The JSON Pointer of a place. */
    public static String pointer(List<String> path) { throw new UnsupportedOperationException(); }

    /** The value at a place, or null. */
    public JsonElement get(List<String> path) { throw new UnsupportedOperationException(); }

    /** Whether the value at a place is not to be edited: the member {@code $schema} of the file, which says where its schema is. */
    public boolean isReadOnly(List<String> path) { throw new UnsupportedOperationException(); }

    /** Changes the value at a place; the root is the empty place. */
    public Outcome set(List<String> path, JsonElement value) { throw new UnsupportedOperationException(); }

    /** Adds a member to the object at a place. */
    public Outcome addMember(List<String> objectPath, String name, JsonElement value) { throw new UnsupportedOperationException(); }

    /** Adds an element at the end of the array at a place. */
    public Outcome addElement(List<String> arrayPath, JsonElement value) { throw new UnsupportedOperationException(); }

    /** Removes the member or the element at a place. */
    public Outcome remove(List<String> path) { throw new UnsupportedOperationException(); }

    /** Writes the file. */
    public void save() throws ConfigException { throw new UnsupportedOperationException(); }

    /** A new value of the given kind, with a text for the scalars; null when the text is not a number. */
    public static JsonElement newValue(String type, String text) { throw new UnsupportedOperationException(); }

    /** The kind of a value: object, array, string, number, boolean or null. */
    public static String typeOf(JsonElement v) { throw new UnsupportedOperationException(); }
}
