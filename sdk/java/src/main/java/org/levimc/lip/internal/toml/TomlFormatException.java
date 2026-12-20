package org.levimc.lip.internal.toml;

/**
 * A file that is not a TOML file of the kind lip reads (protocol/lip-protocol.7.scd, "Files"): not UTF-8 text, not TOML,
 * or holding a value that JSON cannot represent. The message says what is wrong, and where when that is known; it
 * does not name the file.
 */
public class TomlFormatException extends IllegalArgumentException {
    private static final long serialVersionUID = 1L;

    public TomlFormatException(String message) {
        super(message);
    }

    public TomlFormatException(String message, Throwable cause) {
        super(message, cause);
    }
}
