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
 * The local store of a data directory ({@code <dataDir>/local}): copies of the archives and folders the user picked,
 * each in a folder named by the hash of its content, so that the same content always has the same path and can be
 * installed again. Where a copy comes from is a {@link Node} (a folder or file, or a document of a storage provider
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

    public static final String DIR_NAME = "local";

    public static final int HASH_DIGITS = 12;

    public static final int MAX_DEPTH = 32;

    /** A local folder or file as a {@link Node} (links are left out). */
    public static Node fileNode(File f) { throw new UnsupportedOperationException(); }

    public static File localDir(File root) { throw new UnsupportedOperationException(); }

    public static File importArchive(File root, String displayName, Opener opener) throws IOException { throw new UnsupportedOperationException(); }

    public static File importDirectory(File root, Node folder) throws IOException { throw new UnsupportedOperationException(); }
}
