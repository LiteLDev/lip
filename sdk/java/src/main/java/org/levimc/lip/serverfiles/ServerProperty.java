package org.levimc.lip.serverfiles;

import java.util.List;

/**
 * A property of server.properties (lip-tui(1), "Configuration"): a line that does not start with '#' and contains '='.
 */
public final class ServerProperty {
    final int line;
    private final String key;

    public String key() {
        return key;
    }

    private final String original;

    /** The value read. */
    public String original() {
        return original;
    }

    private final List<String> comment;

    /** The lines of the comment that follows the property in the file, without their '#'. */
    public List<String> comment() {
        return comment;
    }

    private final PropertyType type;

    /** The type that the "Allowed values:" line of the comment gives; {@link PropertyType#TEXT} without one. */
    public PropertyType type() {
        return type;
    }

    String value;

    ServerProperty(int line, String key, String value, List<String> comment, PropertyType type) {
        this.line = line;
        this.key = key;
        this.value = value;
        this.original = value;
        this.comment = comment;
        this.type = type;
    }

    /** The value, as the user changed it. */
    public String value() {
        return value;
    }

    /** Whether the value is not the one read. */
    public boolean changed() {
        return !value.equals(original);
    }
}
