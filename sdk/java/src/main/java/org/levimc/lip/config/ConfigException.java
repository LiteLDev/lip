package org.levimc.lip.config;

/** A failure of {@link ConfigStore}; {@link #kind} says which. */
public final class ConfigException extends Exception {
    public enum Kind {
        /** A name that is not a configuration key of the scope. */
        KEY,
        /** A value that is not valid for its key: a file with it would be invalid against the schema of the scope. */
        VALUE,
        /** A configuration file (or {@code liprc.json}) that cannot be read, and is read as giving no key a value. */
        FILE,
        /** A configuration file that cannot be written, or a config directory or workspace that is unknown. */
        IO
    }

    public final Kind kind;
    /** The key of a {@code KEY} or {@code VALUE} failure; null otherwise. */
    public final String key;
    /** The path of a {@code FILE} or {@code IO} failure; null when none. */
    public final String path;

    ConfigException(Kind kind, String key, String path, String message, Throwable cause) {
        super(message, cause);
        this.kind = kind;
        this.key = key;
        this.path = path;
    }
}
