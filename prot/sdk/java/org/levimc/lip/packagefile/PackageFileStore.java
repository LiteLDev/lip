// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import java.io.File;
import java.io.IOException;
import java.nio.file.Files;

/** Reads and writes the {@code lip.toml} of a directory for the editor. */
public final class PackageFileStore {
    private PackageFileStore() { throw new UnsupportedOperationException(); }

    /**
     * Reads the {@code lip.toml} of a directory; one that does not exist has no text. Throws
     * {@link TomlFormatException} when it is not a TOML file that represents a JSON object, and {@link IOException}
     * when it cannot be read.
     */
    public static PackageFileText read(File directory) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * The text to write for a draft: for a file that exists, its text changed as little as it can be, or written whole
     * when it cannot be; otherwise written whole ({@link TomlJson#serialize}).
     */
    public static PackageFileUpdate update(PackageFileText file, PackageDraft draft) { throw new UnsupportedOperationException(); }

    /** Whether the file is still as it was read: false when it was changed, created or deleted since. */
    public static boolean unchanged(PackageFileText file) { throw new UnsupportedOperationException(); }

    /**
     * Writes the text to the file atomically (prot/lip-protocol.7.scd, "Files"): to {@code lip.toml.tmp} next to it,
     * which then replaces it. A byte order mark that the file had is kept.
     */
    public static void write(PackageFileText file, String text) throws IOException { throw new UnsupportedOperationException(); }
}
