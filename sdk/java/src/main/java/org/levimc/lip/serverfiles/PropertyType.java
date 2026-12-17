package org.levimc.lip.serverfiles;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Metadata for one typed {@code server.properties} key: {@link #type()} is "string", "bool", "int" or "enum". */
public final class PropertyType {
    enum Kind {
        BOOLEAN,
        CHOICE,
        INTEGER,
        TEXT,
    }

    static final PropertyType TEXT = new PropertyType("", Kind.TEXT, Collections.<String>emptyList(), null, null);

    private final String key;
    private final String type;
    private final Kind kind;
    private final List<String> values;
    private final Long min;
    private final Long max;

    public PropertyType(String key, String type, List<String> values) {
        this.key = key == null ? "" : key;
        this.type = type == null ? "string" : type;
        this.kind = kindOf(this.type);
        this.values = values == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(values));
        this.min = null;
        this.max = null;
    }

    PropertyType(String key, Kind kind, List<String> choices, Long min, Long max) {
        this.key = key == null ? "" : key;
        this.kind = kind;
        this.type = typeOf(kind);
        this.values = choices == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(choices));
        this.min = min;
        this.max = max;
    }

    private static Kind kindOf(String type) {
        switch (type) {
            case "bool": return Kind.BOOLEAN;
            case "enum": return Kind.CHOICE;
            case "int": return Kind.INTEGER;
            default: return Kind.TEXT;
        }
    }

    private static String typeOf(Kind kind) {
        switch (kind) {
            case BOOLEAN: return "bool";
            case CHOICE: return "enum";
            case INTEGER: return "int";
            default: return "string";
        }
    }

    public String key() {
        return key;
    }

    public String type() {
        return type;
    }

    public List<String> values() {
        return values;
    }

    Kind kind() {
        return kind;
    }

    List<String> choices() {
        return values;
    }

    Long min() {
        return min;
    }

    Long max() {
        return max;
    }

    String check(String value) {
        switch (kind) {
            case BOOLEAN:
                return value.equals("true") || value.equals("false") ? null : "The value is \"true\" or \"false\".";
            case CHOICE:
                return values.contains(value) ? null : "The value is one of " + String.join(", ", values) + ".";
            case INTEGER: {
                Long number = ServerProperties.number(value);
                if (number == null) return "The value is an integer.";
                if (number < (min == null ? Long.MIN_VALUE : min) || number > (max == null ? Long.MAX_VALUE : max)) {
                    return max == null ? "The value is an integer, at least " + min + "."
                            : min == null ? "The value is an integer, at most " + max + "."
                            : "The value is an integer from " + min + " to " + max + ".";
                }
                return null;
            }
            default:
                return value.indexOf('\n') >= 0 || value.indexOf('\r') >= 0 ? "The value is one line." : null;
        }
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof PropertyType)) return false;
        PropertyType p = (PropertyType) o;
        return key.equals(p.key) && type.equals(p.type) && values.equals(p.values);
    }

    @Override
    public int hashCode() {
        return Objects.hash(key, type, values);
    }

    @Override
    public String toString() {
        return "PropertyType{" + key + ":" + type + "}";
    }
}
