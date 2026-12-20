package org.levimc.lip.internal.pkgfile;

/** A package file that is not valid (protocol/lip.toml.5.scd); the message says why, as lip words it. */
public class PackageFormatException extends IllegalArgumentException {
    private static final long serialVersionUID = 1L;

    public PackageFormatException(String message) {
        super(message);
    }

    public PackageFormatException(String message, Throwable cause) {
        super(message, cause);
    }
}
