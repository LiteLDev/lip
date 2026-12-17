package org.levimc.lip.serverfiles;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** The type of a property of server.properties: its kind, its choices and its bounds, as its comment says. */
public final class PropertyType {
    /** What a value may be. */
    public enum Kind {
        /** "true" or "false". */
        BOOLEAN,
        /** One of the choices. */
        CHOICE,
        /** An integer, between {@link #min()} and {@link #max()} when they are given. */
        INTEGER,
        /** Any text of one line. */
        TEXT,
    }

    /** Any text. */
    public static final PropertyType TEXT = new PropertyType(Kind.TEXT, Collections.<String>emptyList(), null, null);

    private final String key;

    /** The key of the property that has this type ({@link ServerFiles#PROPERTIES}); "" for a type of no key. */
    public String key() {
        return key;
    }

    /** The type as lip-sdk(3) names it: "bool", "enum", "int" or "string". */
    public String type() {
        switch (kind) {
            case BOOLEAN:
                return "bool";
            case CHOICE:
                return "enum";
            case INTEGER:
                return "int";
            default:
                return "string";
        }
    }

    /** The values of an "enum" and of a "bool" ({@link #choices()}). */
    public List<String> values() {
        return choices;
    }

    private final Kind kind;

    public Kind kind() {
        return kind;
    }

    private final List<String> choices;

    /** The values of a {@link Kind#CHOICE}, and "true" and "false" for a {@link Kind#BOOLEAN}; else empty. */
    public List<String> choices() {
        return choices;
    }

    private final Long min;

    /** The least value of an {@link Kind#INTEGER}; null for none. */
    public Long min() {
        return min;
    }

    private final Long max;

    /** The greatest value of an {@link Kind#INTEGER}; null for none. */
    public Long max() {
        return max;
    }

    public PropertyType(Kind kind, List<String> choices, Long min, Long max) {
        this("", kind, choices, min, max);
    }

    /** The type of the property {@code key}. */
    public PropertyType(String key, Kind kind, List<String> choices, Long min, Long max) {
        this.key = key;
        this.kind = kind;
        this.choices = Collections.unmodifiableList(new ArrayList<>(choices));
        this.min = min;
        this.max = max;
    }

    /** Why {@code value} is not a value of this type, in English; null when it is one. */
    public String check(String value) {
        switch (kind) {
            case BOOLEAN:
                return value.equals("true") || value.equals("false") ? null : "The value is \"true\" or \"false\".";
            case CHOICE:
                return choices.contains(value) ? null : "The value is one of " + String.join(", ", choices) + ".";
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
}
