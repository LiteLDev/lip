package org.levimc.lip.sources;

import java.io.ByteArrayOutputStream;
import java.io.Closeable;
import java.io.IOException;
import java.io.InputStream;
import java.util.Collection;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * An archive that packages and assets are installed from (lip-package(7), "Terms"; lip-sdk(3), "sources"): files
 * named by their '/'-separated relative paths, in the order of the archive (ordinal for a directory, entry order for
 * a ZIP archive).
 */
public interface ArchiveSource extends Closeable {
    /** The files, in the order of the archive. */
    List<String> files();

    /**
     * The content of the file {@code file}, one of {@link #files}. Fails with {@code ERR_PKG_TASK_CANCELLED} when
     * {@code cancel} fired, and with {@code ERR_PKG_OPERATION_FAILED} when it cannot be read.
     */
    default byte[] open(String file, Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException("ERR_PKG_TASK_CANCELLED", "the operation was cancelled");
        }
        try (InputStream in = stream(file)) {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            for (int n; (n = in.read(buf)) > 0; ) {
                if (cancel != null && cancel.isCancelled()) {
                    throw new LipException("ERR_PKG_TASK_CANCELLED", "the operation was cancelled");
                }
                out.write(buf, 0, n);
            }
            return out.toByteArray();
        } catch (IOException e) {
            throw new LipException("ERR_PKG_OPERATION_FAILED", "cannot read " + file + ": " + e.getMessage(), e);
        }
    }

    /** Opens the file {@code file}, one of {@link #files}, as a stream. */
    InputStream stream(String file) throws IOException;

    /** The size of the file {@code file} in bytes; -1 when the archive does not know it. */
    long size(String file);

    /**
     * Hints that the files {@code files} are about to be read, so that an archive that fetches lazily fetches them at
     * once; an archive that holds its content does nothing.
     */
    default void prefetch(Collection<String> files) throws IOException {
    }

    /** Releases what the archive holds; an archive that holds nothing does nothing. */
    @Override
    default void close() throws IOException {
    }
}
