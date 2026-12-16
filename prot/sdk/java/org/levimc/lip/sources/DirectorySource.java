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
import java.nio.file.Files;
import java.util.List;

/**
 * A directory archive (prot/lip-package.7.scd, "Terms"): the regular files below a directory of the local file system, keyed
 * by their '/'-separated path relative to it, in ordinal order. Links are not followed and special files are left
 * out; a directory that cannot be read fails the listing rather than being left out. Files are read where they are,
 * when opened.
 */
public final class DirectorySource implements ArchiveSource {
    /** Lists the files below {@code root}. */
    public DirectorySource(File root) throws IOException { throw new UnsupportedOperationException(); }

    @Override
    public List<String> files() { throw new UnsupportedOperationException(); }

    @Override
    public InputStream stream(String key) throws IOException { throw new UnsupportedOperationException(); }

    @Override
    public long size(String key) { throw new UnsupportedOperationException(); }
}
