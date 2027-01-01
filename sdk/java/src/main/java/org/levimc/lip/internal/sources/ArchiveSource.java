package org.levimc.lip.internal.sources;

import java.io.ByteArrayOutputStream;
import java.io.FilterInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.InterruptedIOException;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.StreamArchiveReader;

/** A directory archive or a ZIP archive that the SDK opens (lip-package(7), "Terms"). */
abstract class ArchiveSource implements StreamArchiveReader {
    /** The content of the file {@code key}; IOException when it is not one of the archive. */
    abstract InputStream stream(String key) throws IOException;

    @Override
    public final InputStream openStream(String file, Cancel cancel) throws LipException {
        check(cancel);
        try {
            InputStream in = stream(file);
            return new FilterInputStream(in) {
                private void check() throws IOException {
                    if (cancel != null && cancel.isCancelled()) throw new InterruptedIOException("the operation was cancelled");
                }

                @Override
                public int read() throws IOException {
                    check();
                    return in.read();
                }

                @Override
                public int read(byte[] b, int off, int len) throws IOException {
                    check();
                    return in.read(b, off, len);
                }
            };
        } catch (IOException | IllegalStateException e) {
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, "cannot read " + file + ": " + e.getMessage(), e);
        }
    }

    @Override
    public final byte[] open(String file, Cancel cancel) throws LipException {
        check(cancel);
        try (InputStream in = stream(file)) {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            for (int n; (n = in.read(buf)) > 0; ) {
                check(cancel);
                out.write(buf, 0, n);
            }
            return out.toByteArray();
        } catch (IOException e) {
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, "cannot read " + file + ": " + e.getMessage(), e);
        }
    }

    private static void check(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled");
        }
    }
}
