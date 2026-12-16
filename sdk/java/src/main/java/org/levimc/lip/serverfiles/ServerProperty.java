package org.levimc.lip.serverfiles;

import java.util.List;

/**
 * A property of server.properties (lip-tui(1), "Configuration"): a line that does not start with '#' and contains '='.
 */
public final class ServerProperty {
    final int line;
    public final String key;
    /** The value read. */
    public final String original;
    /** The lines of the comment that follows the property in the file, without their '#'. */
    public final List<String> comment;
    /** The type that the "Allowed values:" line of the comment gives; {@link PropertyType#TEXT} without one. */
    public final PropertyType type;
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
