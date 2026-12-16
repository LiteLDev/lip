package org.levimc.lip.packagefile;

/**
 * A {@code lip.toml} that cannot be edited as a {@link PackageDraft}: a key of prot/lip.toml.5.scd holds a value of
 * another type than the one it must have, which the editor has no field for, or the file is of another format.
 */
public final class PackageDraftException extends IllegalArgumentException {
    private static final long serialVersionUID = 1L;

    PackageDraftException(String message) {
        super(message);
    }
}
