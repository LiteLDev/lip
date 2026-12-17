// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.content;

import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.util.List;

/**
 * The local store of a workspace ({@code <workspace>/.lip/local}, prot/lip-workspace.7.scd, "Content packages"): each
 * archive the user picked, and each folder as a ZIP archive of its files, is one file named by its SHA-256 (64
 * lowercase hexadecimal digits), so that the same content always has the same path and can be installed again. An
 * entry that no installed package records is removed when an operation completes. The legacy store of a data
 * directory ({@code <data>/local/<12 hexadecimal digits>/}) is copied into it as the engine reads its sources
 * ({@link #migrate}). Where a copy comes from is a {@link Node} (a folder or file, or a document of a storage provider
 * that the program reads, such as the Storage Access Framework of Android) or an {@link Opener} of an archive.
 */
public final class LocalSources {
    private LocalSources() { throw new UnsupportedOperationException(); }

    public interface Opener {
        InputStream open() throws IOException;
    }

    public interface Node {
        String name();

        boolean isDirectory();

        List<Node> children() throws IOException;

        InputStream open() throws IOException;
    }

    /** The path of the store below the workspace. */
    public static final String DIR_NAME = ".lip/local";

    /** The digits of the name of a file of the store: a whole SHA-256. */
    public static final int HASH_DIGITS = 64;

    public static final int MAX_DEPTH = 32;

    /** A local folder or file as a {@link Node} (links are left out). */
    public static Node fileNode(File f) { throw new UnsupportedOperationException(); }

    /** The local store of {@code workspace}. */
    public static File localDir(File workspace) { throw new UnsupportedOperationException(); }

    /**
     * Where the local source {@code path} is in the store of {@code workspace}: a file or folder of the legacy store of
     * a data directory ({@code <data>/local/<12 hexadecimal digits>/<name>}) is copied into it as one file (and left
     * where it was);
     * any other path is returned as it is.
     */
    public static File migrate(File workspace, File path) throws IOException { throw new UnsupportedOperationException(); }

    /** Copies an archive into the store of {@code workspace} as {@code .lip/local/<sha256>}; returns that file. */
    public static File importArchive(File workspace, String displayName, Opener opener) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * Writes the files of a folder, in the order of their names, into a ZIP archive in the store of {@code workspace}
     * ({@code .lip/local/<sha256>}); returns that file. The same files give the same archive.
     */
    public static File importDirectory(File workspace, Node folder) throws IOException { throw new UnsupportedOperationException(); }
}
