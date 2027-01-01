package org.levimc.lip.internal.engine;

import org.levimc.lip.internal.toml.TextFormats;

import java.io.EOFException;
import java.io.IOException;
import java.io.InputStream;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ConcurrentHashMap;
import java.util.zip.CRC32;
import java.util.zip.DataFormatException;
import java.util.zip.Inflater;
import java.util.zip.ZipException;

/** A ZIP archive read from {@link Bytes}; several threads may read it at once. */
final class ZipArchive extends Archive {
    /** The archive uses a feature that this reader leaves to {@link java.util.zip.ZipFile}. */
    static final class Unsupported extends IOException {
        Unsupported(String why) {
            super(why);
        }
    }

    private static final class Entry {
        String name;
        int method;
        long crc, packed, size, header;
    }

    private final Bytes bytes;
    private final String what;
    private final List<String> files;
    private final Map<String, Entry> entries = new HashMap<>();
    private final Set<String> checked = Collections.newSetFromMap(new ConcurrentHashMap<String, Boolean>());

    ZipArchive(Bytes bytes, String what) throws IOException {
        this.bytes = bytes;
        this.what = what;
        try {
            files = Collections.unmodifiableList(scan());
        } catch (IllegalArgumentException e) {
            throw new IOException("an entry path is not UTF-8");
        }
    }

    private List<String> scan() throws IOException {
        long len = bytes.size();
        if (len < 22) throw new IOException("not a ZIP file");
        byte[] head = bytes.bytes(0, 4);
        if (le(head, 0, 4) != 0x04034b50 && le(head, 0, 4) != 0x06054b50) throw new IOException("not a ZIP file");
        int tailLength = (int) Math.min(len, 65557);
        byte[] tail = bytes.bytes(len - tailLength, tailLength);
        int e = tail.length - 22;
        while (e >= 0 && le(tail, e, 4) != 0x06054b50) e--;
        if (e < 0) throw new IOException("no end of central directory");
        long count = le(tail, e + 10, 2), size = le(tail, e + 12, 4), offset = le(tail, e + 16, 4);
        long end = len - tailLength + e;
        if ((count == 0xffff || size == 0xffffffffL || offset == 0xffffffffL) && e >= 20 && le(tail, e - 20, 4) == 0x07064b50) {
            long at = le(tail, e - 12, 8);
            if (at < 0 || at > len - 56) throw new IOException("bad ZIP64 end of central directory");
            byte[] z64 = bytes.bytes(at, 56);
            if (le(z64, 0, 4) != 0x06064b50) throw new IOException("bad ZIP64 end of central directory");
            count = le(z64, 32, 8);
            size = le(z64, 40, 8);
            offset = le(z64, 48, 8);
            end = at;
        }
        if (size < 0 || offset < 0 || size > len || offset > len - size || size > Integer.MAX_VALUE - 8) {
            throw new IOException("bad central directory");
        }
        if (offset + size != end) throw new Unsupported("unexpected layout of the central directory");
        byte[] cd = bytes.bytes(offset, (int) size);
        List<String> files = new ArrayList<>();
        int p = 0;
        for (long i = 0; i < count; i++) {
            if (p + 46 > cd.length || le(cd, p, 4) != 0x02014b50) throw new IOException("bad central directory entry");
            int nameLen = (int) le(cd, p + 28, 2), extraLen = (int) le(cd, p + 30, 2), skip = extraLen + (int) le(cd, p + 32, 2);
            if (p + 46 + nameLen + skip > cd.length) throw new IOException("bad central directory entry");
            String name = TextFormats.utf8(Arrays.copyOfRange(cd, p + 46, p + 46 + nameLen));
            long mode = le(cd, p + 5, 1) == 3 ? le(cd, p + 38, 4) >>> 16 & 0170000 : 0;
            if (mode != 0 && mode != 0100000 && mode != 0040000) throw new IOException("'" + name + "' is not a regular file or directory");
            if (name.isEmpty() || name.startsWith("/") || name.indexOf('\\') >= 0 || ("/" + name + "/").contains("/../")) {
                throw new IOException("invalid entry path '" + name + "'");
            }
            Entry x = new Entry();
            x.name = name;
            x.method = (int) le(cd, p + 10, 2);
            x.crc = le(cd, p + 16, 4);
            x.packed = le(cd, p + 20, 4);
            x.size = le(cd, p + 24, 4);
            x.header = le(cd, p + 42, 4);
            if ((le(cd, p + 8, 2) & 1) != 0) throw new Unsupported("encrypted entry '" + name + "'");
            if (x.method != 0 && x.method != 8) throw new Unsupported("invalid compression method of '" + name + "'");
            if (x.packed == 0xffffffffL || x.size == 0xffffffffL || x.header == 0xffffffffL) {
                zip64(x, cd, p + 46 + nameLen, p + 46 + nameLen + extraLen);
            }
            if (x.packed < 0 || x.size < 0 || x.header < 0 || x.header > len - 30 || x.packed > len) {
                throw new IOException("bad central directory entry");
            }
            if (!name.endsWith("/") && mode != 0040000) {
                files.add(name);
                entries.put(name, x);
            }
            p += 46 + nameLen + skip;
        }
        return files;
    }

    private static void zip64(Entry x, byte[] cd, int p, int end) throws IOException {
        while (p + 4 <= end) {
            int id = (int) le(cd, p, 2), n = (int) le(cd, p + 2, 2);
            p += 4;
            if (p + n > end) break;
            if (id == 1) {
                int q = p;
                if (x.size == 0xffffffffL && q + 8 <= p + n) { x.size = le(cd, q, 8); q += 8; }
                if (x.packed == 0xffffffffL && q + 8 <= p + n) { x.packed = le(cd, q, 8); q += 8; }
                if (x.header == 0xffffffffL && q + 8 <= p + n) x.header = le(cd, q, 8);
                return;
            }
            p += n;
        }
    }

    private static long le(byte[] b, int at, int n) {
        long v = 0;
        for (int i = n - 1; i >= 0; i--) v = v << 8 | (b[at + i] & 0xff);
        return v;
    }

    private Entry entry(String path) throws IOException {
        Entry x = entries.get(path);
        if (x == null) throw new IOException(path + " is not in " + what);
        return x;
    }

    private long data(Entry x) throws IOException {
        byte[] h = bytes.bytes(x.header, 30);
        if (le(h, 0, 4) != 0x04034b50) throw new ZipException("invalid LOC header of '" + x.name + "'");
        long at = x.header + 30 + le(h, 26, 2) + le(h, 28, 2);
        if (at + x.packed > bytes.size()) throw new ZipException("the data of '" + x.name + "' is cut off");
        return at;
    }

    @Override
    List<String> files() {
        return files;
    }

    @Override
    boolean concurrentReads() {
        return true;
    }

    @Override
    long size(String path) {
        Entry x = entries.get(path);
        return x == null ? -1 : x.size;
    }

    @Override
    Bytes window(String path) throws IOException {
        Entry x = entry(path);
        return x.method == 0 && x.packed == x.size ? bytes.window(data(x), x.size) : null;
    }

    @Override
    InputStream open(String path) throws IOException {
        Entry x = entry(path);
        long at = data(x);
        InputStream raw = bytes.stream(at, x.packed);
        return new Checked(x, x.method == 0 ? raw : new Inflating(raw, x));
    }

    @Override
    boolean checkable(String path) {
        return entries.containsKey(path) && !checked.contains(path);
    }

    @Override
    void check(String path) throws IOException {
        try (InputStream in = open(path)) {
            Bytes.copy(in, null);
        }
        checked.add(path);
    }

    @Override
    public void close() {
        bytes.close();
    }

    /** Checks the size and the CRC-32 of an entry once all of it is read. */
    private final class Checked extends InputStream {
        private final Entry x;
        private final InputStream in;
        private final CRC32 crc = new CRC32();
        private long n;

        Checked(Entry x, InputStream in) {
            this.x = x;
            this.in = in;
        }

        @Override
        public int read() throws IOException {
            byte[] one = new byte[1];
            return read(one, 0, 1) < 0 ? -1 : one[0] & 0xff;
        }

        @Override
        public int read(byte[] b, int off, int len) throws IOException {
            int r = in.read(b, off, len);
            if (r > 0) {
                crc.update(b, off, r);
                n += r;
                if (n > x.size) throw new ZipException("'" + x.name + "' of " + what + " is larger than recorded");
            } else if (r < 0) {
                if (n != x.size) throw new ZipException("'" + x.name + "' of " + what + " is shorter than recorded");
                if (crc.getValue() != x.crc) throw new ZipException("'" + x.name + "' of " + what + " has a wrong checksum");
            }
            return r;
        }

        @Override
        public int available() {
            return (int) Math.min(Integer.MAX_VALUE, Math.max(0, x.size - n));
        }

        @Override
        public void close() throws IOException {
            in.close();
        }
    }

    private static final class Inflating extends InputStream {
        private final InputStream in;
        private final Entry x;
        private final Inflater inf = new Inflater(true);
        private final byte[] buf;
        private boolean padded, ended;

        Inflating(InputStream in, Entry x) {
            this.in = in;
            this.x = x;
            this.buf = new byte[(int) Math.max(512, Math.min(32768, x.packed))];
        }

        @Override
        public int read() throws IOException {
            byte[] one = new byte[1];
            return read(one, 0, 1) < 0 ? -1 : one[0] & 0xff;
        }

        @Override
        public int read(byte[] b, int off, int len) throws IOException {
            if (len == 0) return 0;
            if (ended) throw new IOException("stream closed");
            try {
                while (true) {
                    int n = inf.inflate(b, off, len);
                    if (n > 0) return n;
                    if (inf.finished() || inf.needsDictionary()) return -1;
                    if (inf.needsInput()) {
                        int r = in.read(buf, 0, buf.length);
                        if (r > 0) {
                            inf.setInput(buf, 0, r);
                        } else if (!padded) {
                            padded = true;
                            inf.setInput(new byte[1], 0, 1);
                        } else {
                            throw new EOFException("unexpected end of the compressed data of '" + x.name + "'");
                        }
                    }
                }
            } catch (DataFormatException e) {
                throw new ZipException("'" + x.name + "' is damaged: " + e.getMessage());
            }
        }

        @Override
        public void close() {
            if (!ended) inf.end();
            ended = true;
        }
    }
}
