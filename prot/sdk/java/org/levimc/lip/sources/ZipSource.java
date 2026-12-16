// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.sources;

import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.util.List;

/**
 * The files of a ZIP archive (prot/lip-package.7.scd, "Terms"), recognised by content. Its central directory is checked first:
 * every entry a regular file or a directory, with a valid UTF-8 '/'-separated path (not empty, no leading '/', no
 * '..' segment, no '\'). Its keys are the entries that do not end with '/', in entry order, each once. Close it when
 * done.
 */
public final class ZipSource implements ArchiveSource {
    private ZipSource() { throw new UnsupportedOperationException(); }

    /** Validates the ZIP archive {@code file} and opens it; IOException when it is not a valid one. */
    public static ZipSource open(File file) throws IOException { throw new UnsupportedOperationException(); }

    @Override
    public List<String> files() { throw new UnsupportedOperationException(); }

    @Override
    public InputStream stream(String key) throws IOException { throw new UnsupportedOperationException(); }

    @Override
    public long size(String key) { throw new UnsupportedOperationException(); }

    @Override
    public void close() throws IOException { throw new UnsupportedOperationException(); }
}
