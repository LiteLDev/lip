// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

import com.google.gson.JsonElement;

/** A configuration file as the editor shows it. */
public final class ReadResult {
    String format;

    public String format() { throw new UnsupportedOperationException(); }

    JsonElement value;

    /** The value; null when the file cannot be parsed, which is then only shown (see {@link #text()}). */
    public JsonElement value() { throw new UnsupportedOperationException(); }

    String parseError;

    /** Why the file cannot be parsed. */
    public String parseError() { throw new UnsupportedOperationException(); }

    String text;

    /** The text of a file that cannot be parsed. */
    public String text() { throw new UnsupportedOperationException(); }

    String schemaRef;

    /** The schema reference of the file, null without a schema. */
    public String schemaRef() { throw new UnsupportedOperationException(); }

    boolean schemaMember;

    /** Whether {@link #schemaRef()} is the member or the key {@code $schema}, which is not to be edited. */
    public boolean schemaMember() { throw new UnsupportedOperationException(); }

    String schemaError;

    /** Why the schema is not used. */
    public String schemaError() { throw new UnsupportedOperationException(); }

    Report report = Report.empty();

    public Report report() { throw new UnsupportedOperationException(); }
}
