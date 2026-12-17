package org.levimc.lip.modconfig;

import com.google.gson.JsonElement;

/** Result of {@link ModConfig#read}: {@link #format()} is "json" or "toml". */
public final class ReadResult {
    String format;
    JsonElement value;
    private Node node;
    String parseError;
    String text;
    String schemaRef;
    boolean schemaMember;
    String schemaError;
    Report report = Report.empty();

    ReadResult() {
    }

    public ReadResult(String format, Node value, String schemaRef, String schemaError, Report report) {
        this.format = format;
        this.node = value;
        try {
            this.value = value == null ? null : value.toJson();
        } catch (ConfigException e) {
            this.value = null;
        }
        this.schemaRef = schemaRef;
        this.schemaError = schemaError;
        this.report = report == null ? Report.empty() : report;
    }

    public String format() {
        return format;
    }

    public synchronized Node value() {
        if (node == null && value != null) node = Node.of(value);
        return node;
    }

    String parseError() {
        return parseError;
    }

    String text() {
        return text;
    }

    public String schemaRef() {
        return schemaRef;
    }

    boolean schemaMember() {
        return schemaMember;
    }

    public String schemaError() {
        return schemaError;
    }

    public Report report() {
        return report;
    }
}
