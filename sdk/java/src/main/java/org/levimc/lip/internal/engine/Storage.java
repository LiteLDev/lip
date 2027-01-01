package org.levimc.lip.internal.engine;

import java.io.ByteArrayInputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.RandomAccessFile;
import java.nio.ByteBuffer;
import java.nio.channels.FileChannel;

/**
 * Extracted data that one operation holds: in memory up to a budget, beyond it in a {@code <N>.tmp} file of the
 * cache directory, which closing deletes.
 */
final class Storage {
    static volatile long budget = 16L * 1024 * 1024;

    static final class Blob {
        private final byte[] data;
        private final Bytes spilled;

        private Blob(byte[] data, Bytes spilled) {
            this.data = data;
            this.spilled = spilled;
        }

        InputStream open() {
            return data != null ? new ByteArrayInputStream(data) : spilled.stream();
        }

        Bytes bytes() {
            return data != null ? Bytes.of(data) : spilled;
        }

        long size() {
            return data != null ? data.length : spilled.size();
        }
    }

    private final File cacheDir;
    private long used, end;
    private File file;
    private RandomAccessFile raf;
    private Bytes spill;
    private boolean closed;

    Storage(File cacheDir) {
        this.cacheDir = cacheDir;
    }

    synchronized Blob keep(byte[] data) {
        if (used + data.length <= budget || cacheDir == null || closed) {
            used += data.length;
            return new Blob(data, null);
        }
        try {
            if (raf == null) {
                file = Bytes.temp(cacheDir);
                raf = new RandomAccessFile(file, "rw");
                FileChannel ch = raf.getChannel();
                spill = new Bytes() {
                    @Override long size() { return Long.MAX_VALUE; }
                    @Override int read(long at, byte[] b, int off, int n) throws IOException {
                        return ch.read(ByteBuffer.wrap(b, off, n), at);
                    }
                };
            }
            FileChannel ch = raf.getChannel();
            ByteBuffer buf = ByteBuffer.wrap(data);
            long at = end;
            while (buf.hasRemaining()) ch.write(buf, at + buf.position());
            end += data.length;
            return new Blob(null, spill.window(at, data.length));
        } catch (IOException e) {
            used += data.length;
            return new Blob(data, null);
        }
    }

    synchronized void close() {
        closed = true;
        if (raf != null) {
            try {
                raf.close();
            } catch (IOException ignored) {
            }
            raf = null;
        }
        if (file != null) file.delete();
    }
}
