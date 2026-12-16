package org.levimc.lip.packagefile;

/**
 * {@link PackageFiles#init} or {@link PackageFiles#migrate} cannot be carried out, and changed nothing: the message
 * says why, and what to do, in words for the user.
 */
public class PackageFileException extends Exception {
    private static final long serialVersionUID = 1L;

    public PackageFileException(String message) {
        super(message);
    }

    public PackageFileException(String message, Throwable cause) {
        super(message, cause);
    }
}
