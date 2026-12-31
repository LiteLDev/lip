package org.levimc.lip.sources;

import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.RandomAccessFile;
import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.CodingErrorAction;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Package-private ZIP implementation of {@link ArchiveSource}.
 */
final class ZipSource implements ArchiveSource, org.levimc.lip.host.StreamArchiveReader {
    private final File file;
    private final ZipFile zip;
    private final List<String> keys;
    private final Set<String> keySet;

    private ZipSource(File file, ZipFile zip, List<String> keys) {
        this.file = file;
        this.zip = zip;
        this.keys = keys;
        this.keySet = new HashSet<>(keys);
    }

    /** Validates the ZIP archive {@code file} and opens it; IOException when it is not a valid one. */
    public static ZipSource open(File file) throws IOException {
        List<String> keys = scan(file);
        ZipFile zip = new ZipFile(file);
        try {
            for (String k : keys) if (zip.getEntry(k) == null) throw new IOException("the entry " + k + " of " + file + " is not found");
        } catch (IOException | RuntimeException e) {
            zip.close();
            throw e;
        }
        return new ZipSource(file, zip, Collections.unmodifiableList(keys));
    }

    @Override
    public List<String> files() {
        return keys;
    }

    @Override
    public byte[] open(String file, Cancel cancel) throws LipException {
        return DirectorySource.readAll(this, file, cancel);
    }

    @Override
    public InputStream openStream(String file, Cancel cancel) throws LipException {
        return DirectorySource.openStream(this, file, cancel);
    }

    InputStream stream(String key) throws IOException {
        ZipEntry e = keySet.contains(key) ? zip.getEntry(key) : null;
        if (e == null) throw new IOException(key + " is not a file of " + file);
        return zip.getInputStream(e);
    }

    long size(String key) {
        ZipEntry e = keySet.contains(key) ? zip.getEntry(key) : null;
        return e == null ? -1 : e.getSize();
    }

    @Override
    public void close() throws IOException {
        zip.close();
    }

    /** Reads the central directory: the regular files, or IOException when the archive is not valid. */
    private static List<String> scan(File file) throws IOException {
        try (RandomAccessFile f = new RandomAccessFile(file, "r")) {
            long len = f.length();
            byte[] head = new byte[4];
            if (len < 22) throw new IOException(file + " is not a ZIP archive");
            f.readFully(head);
            if (le(head, 0, 4) != 0x04034b50 && le(head, 0, 4) != 0x06054b50) throw new IOException(file + " is not a ZIP archive");
            byte[] tail = new byte[(int) Math.min(len, 65557)];
            f.seek(len - tail.length);
            f.readFully(tail);
            int e = tail.length - 22;
            while (e >= 0 && le(tail, e, 4) != 0x06054b50) e--;
            if (e < 0) throw new IOException(file + " has no end of central directory");
            long count = le(tail, e + 10, 2), size = le(tail, e + 12, 4), offset = le(tail, e + 16, 4);
            if ((count == 0xffff || size == 0xffffffffL || offset == 0xffffffffL) && e >= 20 && le(tail, e - 20, 4) == 0x07064b50) {
                byte[] z64 = new byte[56];
                f.seek(le(tail, e - 12, 8));
                f.readFully(z64);
                if (le(z64, 0, 4) != 0x06064b50) throw new IOException(file + " has a bad ZIP64 end of central directory");
                count = le(z64, 32, 8);
                size = le(z64, 40, 8);
                offset = le(z64, 48, 8);
            }
            if (size > len || offset > len - size || size > Integer.MAX_VALUE) throw new IOException(file + " has a bad central directory");
            byte[] cd = new byte[(int) size];
            f.seek(offset);
            f.readFully(cd);
            Set<String> files = new LinkedHashSet<>();
            int p = 0;
            for (long i = 0; i < count; i++) {
                if (p + 46 > cd.length || le(cd, p, 4) != 0x02014b50) throw new IOException(file + " has a bad central directory entry");
                int nameLen = (int) le(cd, p + 28, 2), skip = (int) (le(cd, p + 30, 2) + le(cd, p + 32, 2));
                if (p + 46 + nameLen > cd.length) throw new IOException(file + " has a bad central directory entry");
                String name = utf8(Arrays.copyOfRange(cd, p + 46, p + 46 + nameLen), file);
                long mode = le(cd, p + 5, 1) == 3 ? le(cd, p + 38, 4) >>> 16 & 0170000 : 0;
                if (mode != 0 && mode != 0100000 && mode != 0040000) throw new IOException("'" + name + "' of " + file + " is not a regular file or directory");
                if (name.isEmpty() || name.startsWith("/") || name.indexOf('\\') >= 0 || ("/" + name + "/").contains("/../")) {
                    throw new IOException("'" + name + "' of " + file + " is not a valid entry path");
                }
                if (!name.endsWith("/") && mode != 0040000) files.add(name);
                p += 46 + nameLen + skip;
            }
            return new ArrayList<>(files);
        }
    }

    private static String utf8(byte[] b, File file) throws IOException {
        try {
            return StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(b)).toString();
        } catch (CharacterCodingException e) {
            throw new IOException("an entry path of " + file + " is not UTF-8");
        }
    }

    /** The little-endian unsigned integer of {@code n} bytes at {@code at}. */
    private static long le(byte[] b, int at, int n) {
        long v = 0;
        for (int i = n - 1; i >= 0; i--) v = v << 8 | (b[at + i] & 0xff);
        return v;
    }
}
