package org.levimc.lip.modconfig;

import com.google.gson.JsonElement;

/** A configuration file as the editor shows it. */
public final class ReadResult {
    String format;

    public String format() {
        return format;
    }

    JsonElement value;
    private Node node;

    /** The value; null when the file cannot be parsed, which is then only shown (see {@link #text()}). */
    public synchronized Node value() {
        if (node == null && value != null) node = Node.of(value);
        return node;
    }

    String parseError;

    /** Why the file cannot be parsed. */
    public String parseError() {
        return parseError;
    }

    String text;

    /** The text of a file that cannot be parsed. */
    public String text() {
        return text;
    }

    String schemaRef;

    /** The schema reference of the file, null without a schema. */
    public String schemaRef() {
        return schemaRef;
    }

    boolean schemaMember;

    /** Whether {@link #schemaRef()} is the member or the key {@code $schema}, which is not to be edited. */
    public boolean schemaMember() {
        return schemaMember;
    }

    String schemaError;

    /** Why the schema is not used. */
    public String schemaError() {
        return schemaError;
    }

    Report report = Report.empty();

    public Report report() {
        return report;
    }
}
