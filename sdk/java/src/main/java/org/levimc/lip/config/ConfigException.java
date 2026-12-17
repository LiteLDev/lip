package org.levimc.lip.config;

import org.levimc.lip.LipException;

/**
 * A failure of {@link ConfigStore}; {@link #kind()} says which. Its code: {@code ERR_PKG_INVALID_ARGUMENT} for
 * {@code KEY} and {@code VALUE}, {@code ERR_TOML_PARSE} for {@code FILE}, {@code ERR_PKG_OPERATION_FAILED} for
 * {@code IO}.
 */
public final class ConfigException extends LipException {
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

    private final Kind kind;

    public Kind kind() {
        return kind;
    }

    private final String key;

    /** The key of a {@code KEY} or {@code VALUE} failure; null otherwise. */
    public String key() {
        return key;
    }

    private final String path;

    /** The path of a {@code FILE} or {@code IO} failure; null when none. */
    public String path() {
        return path;
    }

    ConfigException(Kind kind, String key, String path, String message, Throwable cause) {
        super(code(kind), message, cause);
        this.kind = kind;
        this.key = key;
        this.path = path;
    }

    private static String code(Kind kind) {
        switch (kind) {
            case KEY:
            case VALUE:
                return "ERR_PKG_INVALID_ARGUMENT";
            case FILE:
                return "ERR_TOML_PARSE";
            default:
                return "ERR_PKG_OPERATION_FAILED";
        }
    }
}
