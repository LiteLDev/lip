package org.levimc.lip.sources;

import java.io.Closeable;
import java.io.IOException;
import java.io.InputStream;
import java.util.Collection;
import java.util.List;

/**
 * A file tree that packages and assets are installed from (lip-package(7), "Terms"): files keyed by their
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
    default void prefetch(Collection<String> keys) throws IOException {
    }

    /** Releases what the source holds; a source that holds nothing does nothing. */
    @Override
    default void close() throws IOException {
    }
}
