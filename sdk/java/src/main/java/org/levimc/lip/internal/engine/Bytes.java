package org.levimc.lip.internal.engine;

import java.io.Closeable;
import java.io.EOFException;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.ByteBuffer;
import java.nio.channels.FileChannel;
import java.nio.file.Files;
import java.nio.file.StandardOpenOption;
import java.util.UUID;

/** Bytes that several threads read at any offset: held in memory, in an open file, or a window of other bytes. */
abstract class Bytes implements Closeable {
    /** Archives up to this size are held in memory. */
    static volatile long inMemory = 1024 * 1024;

    abstract long size();

    /** Reads up to {@code n} bytes at {@code at}; -1 at the end. */
    abstract int read(long at, byte[] b, int off, int n) throws IOException;

    @Override
    public void close() {
    }

    final byte[] bytes(long at, int n) throws IOException {
        byte[] b = new byte[n];
        for (int p = 0, r; p < n; p += r) {
            if ((r = read(at + p, b, p, n - p)) <= 0) throw new EOFException("unexpected end of file");
        }
        return b;
    }

    final InputStream stream(long at, long n) {
        return new InputStream() {
            long pos = at;
            final long end = at + n;

            @Override
            public int read() throws IOException {
                byte[] one = new byte[1];
                return read(one, 0, 1) < 0 ? -1 : one[0] & 0xff;
            }

            @Override
            public int read(byte[] b, int off, int len) throws IOException {
                if (len == 0) return 0;
                if (pos >= end) return -1;
                int r = Bytes.this.read(pos, b, off, (int) Math.min(len, end - pos));
                if (r < 0) throw new EOFException("unexpected end of file");
                pos += r;
                return r;
            }

            @Override
            public int available() {
                return (int) Math.min(Integer.MAX_VALUE, end - pos);
            }
        };
    }

    final InputStream stream() {
        return stream(0, size());
    }

    /** The {@code n} bytes from {@code at}; closing them leaves these open. */
    final Bytes window(long at, long n) {
        return new Bytes() {
            @Override long size() { return n; }

            @Override
            int read(long p, byte[] b, int off, int len) throws IOException {
                if (p >= n) return -1;
                return Bytes.this.read(at + p, b, off, (int) Math.min(len, n - p));
            }
        };
    }

    static Bytes of(byte[] data) {
        return new Bytes() {
            @Override long size() { return data.length; }

            @Override
            int read(long at, byte[] b, int off, int n) {
                if (at >= data.length) return -1;
                int k = (int) Math.min(n, data.length - at);
                System.arraycopy(data, (int) at, b, off, k);
                return k;
            }
        };
    }

    /** The content of {@code f}: in memory when small, else read from the file, which stays open and may be deleted. */
    static Bytes of(File f) throws IOException {
        // A FileChannel shares reading, writing and deleting on Windows.
        FileChannel ch = FileChannel.open(f.toPath(), StandardOpenOption.READ);
        try {
            long size = ch.size();
            Bytes b = new Bytes() {
                @Override long size() { return size; }

                @Override
                int read(long at, byte[] out, int off, int n) throws IOException {
                    return ch.read(ByteBuffer.wrap(out, off, n), at);
                }

                @Override
                public void close() {
                    try {
                        ch.close();
                    } catch (IOException ignored) {
                    }
                }
            };
            if (size > inMemory) return b;
            byte[] data = b.bytes(0, (int) size);
            b.close();
            return of(data);
        } catch (IOException | RuntimeException e) {
            ch.close();
            throw e;
        }
    }

    /** A new name {@code <N>.tmp} in the cache directory, which is created when missing. */
    static File temp(File cacheDir) throws IOException {
        if (cacheDir == null) throw new IOException("there is no cache directory");
        if (!cacheDir.isDirectory() && !cacheDir.mkdirs() && !cacheDir.isDirectory()) throw new IOException("cannot create " + cacheDir);
        return new File(cacheDir, UUID.randomUUID() + ".tmp");
    }

    /** The content of the temporary file {@code tmp}, which closing deletes. */
    static Bytes temporary(File tmp) throws IOException {
        Bytes b;
        try {
            b = of(tmp);
        } catch (IOException e) {
            tmp.delete();
            throw e;
        }
        return new Bytes() {
            @Override long size() { return b.size(); }
            @Override int read(long at, byte[] out, int off, int n) throws IOException { return b.read(at, out, off, n); }

            @Override
            public void close() {
                b.close();
                tmp.delete();
            }
        };
    }

    /** Copies {@code in} to a new temporary file of the cache directory. */
    static File spill(InputStream in, byte[] head, int headLength, File cacheDir) throws IOException {
        File tmp = temp(cacheDir);
        try (OutputStream out = new FileOutputStream(tmp)) {
            if (head != null) out.write(head, 0, headLength);
            copy(in, out);
            return tmp;
        } catch (IOException | RuntimeException e) {
            Files.deleteIfExists(tmp.toPath());
            throw e;
        }
    }

    static long copy(InputStream in, OutputStream out) throws IOException {
        byte[] buf = new byte[65536];
        long total = 0;
        for (int r; (r = in.read(buf)) >= 0; ) {
            if (out != null) out.write(buf, 0, r);
            total += r;
        }
        return total;
    }
}
