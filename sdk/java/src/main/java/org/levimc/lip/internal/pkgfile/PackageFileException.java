package org.levimc.lip.internal.pkgfile;

/**
 * {@link PackageFiles#init} or {@link PackageFiles#migrate} cannot be carried out, and changed nothing: the message
 * says why, and what to do, in words for the user.
 */
class PackageFileException extends Exception {
    private static final long serialVersionUID = 1L;

    /** Whether the failure is that tooth.json, or the package file migrated from it, is not valid. */
    final boolean invalidPackage;

    PackageFileException(String message) {
        this(message, null, false);
    }

    PackageFileException(String message, Throwable cause) {
        this(message, cause, false);
    }

    PackageFileException(String message, Throwable cause, boolean invalidPackage) {
        super(message, cause);
        this.invalidPackage = invalidPackage;
    }
}
