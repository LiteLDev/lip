// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.sources;

import java.io.Closeable;
import java.io.IOException;
import java.io.InputStream;
import java.util.Collection;
import java.util.List;

/**
 * A file tree that packages and assets are installed from (prot/lip-package.7.scd, "Terms"): files keyed by their
 * '/'-separated relative paths, in the order of the source (ordinal for a directory, entry order for a ZIP archive).
 */
public interface Source extends Closeable {
    /** The keys of the files, in the order of the source. */
    List<String> keys();

    /** Opens the file {@code key}, one of {@link #keys}. */
    InputStream open(String key) throws IOException;

    /** The size of the file {@code key} in bytes; -1 when the source does not know it. */
    long size(String key);

    /**
     * Hints that the files {@code keys} are about to be read, so that a source that fetches lazily fetches them at once;
     * a source that holds its content does nothing.
     */
    default void prefetch(Collection<String> keys) throws IOException { throw new UnsupportedOperationException(); }

    /** Releases what the source holds; a source that holds nothing does nothing. */
    @Override
    default void close() throws IOException { throw new UnsupportedOperationException(); }
}
