// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;
import java.util.ArrayList;
import java.util.List;

/**
 * What the user edits of a package file (prot/lip.toml.5.scd, "Keys"), as written: each string is the template as
 * written, not its rendering. Every text is what the user typed; an empty optional text stands for a key that is not
 * written.
 *
 * <p>A draft read from a {@code lip.toml} ({@link #read}) keeps the value it was read from, so that {@link #toJson}
 * changes only what the draft changed: keys that the draft has no field for keep their values.
 */
public final class PackageDraft {
    public String id = "";

    public String version = "";

    public String name = "";

    public String description = "";

    public List<String> tags = new ArrayList<>();

    public String logo = "";

    public List<VariantDraft> variants = new ArrayList<>();

    /** An empty draft; {@link #create} is what {@code lip pkg init} writes. */
    public PackageDraft() { throw new UnsupportedOperationException(); }

    /**
     * What {@code lip pkg init} writes (prot/lip-pkg.1.scd), with the id given: the version 0.1.0 and one entry of the
     * default variant for the server on win-x64.
     */
    public static PackageDraft create(String id) { throw new UnsupportedOperationException(); }

    /**
     * The draft of a {@code lip.toml} as written ({@link TomlJson#parse}). Throws {@link PackageDraftException} when a
     * key that the draft has a field for holds a value of another type.
     */
    public static PackageDraft read(JsonObject written) { throw new UnsupportedOperationException(); }

    /**
     * The {@code lip.toml} as written with the values of the draft: {@code original}, when not null, with the keys of
     * the draft set to its values, and those that it leaves empty removed, every other key kept as it is; format is 4.
     * {@code original} is not changed.
     */
    public JsonObject toJson(JsonObject original) { throw new UnsupportedOperationException(); }

    /** {@link #toJson(JsonObject)} of a new file. */
    public JsonObject toJson() { throw new UnsupportedOperationException(); }
}
