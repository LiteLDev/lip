// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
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
 * An archive that packages and assets are installed from (prot/lip-package.7.scd, "Terms"; prot/lip-sdk.3.scd, "sources"): files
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
