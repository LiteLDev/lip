package org.levimc.lip.internal.engine;

import org.levimc.lip.ArchiveReader;
import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.StreamArchiveReader;

import java.io.ByteArrayInputStream;
import java.io.Closeable;
import java.io.File;
import java.io.FileInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;

import okio.Okio;

/**
 * An archive (package 1): a tree of regular files named by '/'-separated paths from its root. A ZIP
 * archive ({@link #zip}), a directory archive ({@link #directory}), an in-memory archive ({@link #inMemory}),
 * a host {@link ArchiveReader} ({@link #fromReader}), or a git archive ({@link Git}).
 */
abstract class Archive implements Closeable {
    private volatile Set<String> fileSet;

    /** The regular files, in archive order. */
    abstract List<String> files();

    /** Opens the file {@code path}; it must be one of {@link #files()}. */
    abstract InputStream open(String path) throws IOException, PackageException;

    /** Makes the files available before they are opened (one request for a git archive). */
    void prefetch(Collection<String> paths) throws PackageException {
    }

    /** Whether several threads may open and read its files at once. */
    boolean concurrentReads() {
        return false;
    }

    /** The size of the file {@code path}, or -1 when not known. */
    long size(String path) {
        return -1;
    }

    /** The bytes of the file {@code path} where they are stored, or null when they have to be extracted. */
    Bytes window(String path) throws IOException {
        return null;
    }

    /** Whether {@link #check} has something to check of the file {@code path}. */
    boolean checkable(String path) {
        return false;
    }

    /** Extracts the file {@code path} once to check that it is whole. */
    void check(String path) throws IOException {
    }

    @Override
    public void close() {
    }

    final boolean isFile(String path) {
        if (fileSet == null) fileSet = new HashSet<>(files());
        return fileSet.contains(path);
    }

    /** The content of the file {@code path}, or null when the archive has no such file. */
    final byte[] read(String path) throws IOException, PackageException {
        if (!isFile(path)) return null;
        try (InputStream in = open(path)) {
            return readAll(in);
        }
    }

    /** Adapts this archive as a read-only {@link ArchiveReader} (closing it does not close the underlying Archive). */
    final ArchiveReader asReader() {
        return new ReaderView(this);
    }

    static final class ReaderView implements StreamArchiveReader {
        final Archive delegate;

        ReaderView(Archive delegate) {
            this.delegate = delegate;
        }

        @Override
        public List<String> files() {
            return Collections.unmodifiableList(delegate.files());
        }

        @Override
        public byte[] open(String file, Cancel cancel) throws LipException {
            PackageException.checkCancel(cancel);
            if (!delegate.isFile(file)) {
                throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, file + " is not in the archive");
            }
            try {
                byte[] bytes = delegate.read(file);
                if (bytes == null) throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, file + " is not in the archive");
                return bytes;
            } catch (IOException e) {
                throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, "Cannot read " + file + ": " + e.getMessage(), e);
            }
        }

        @Override
        public InputStream openStream(String file, Cancel cancel) throws LipException {
            PackageException.checkCancel(cancel);
            if (!delegate.isFile(file)) {
                throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, file + " is not in the archive");
            }
            try {
                return delegate.open(file);
            } catch (IOException e) {
                throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, "Cannot read " + file + ": " + e.getMessage(), e);
            }
        }

        @Override
        public void close() {
            // Lifecycle is managed by Resolver.
        }
    }

    /** The content of a file of a host's archive: through its stream when it gives one (lip-sdk(3), "Host interfaces"). */
    static InputStream hostStream(ArchiveReader reader, String file, Cancel cancel) throws LipException {
        if (reader instanceof StreamArchiveReader) {
            InputStream in = ((StreamArchiveReader) reader).openStream(file, cancel);
            return in == null ? new ByteArrayInputStream(new byte[0]) : in;
        }
        byte[] data = reader.open(file, cancel);
        return new ByteArrayInputStream(data == null ? new byte[0] : data);
    }

    /** Wraps a host-supplied {@link ArchiveReader} as an internal {@link Archive}. */
    static Archive fromReader(ArchiveReader reader, Cancel cancel) {
        if (reader == null) return inMemory(Collections.<String, byte[]>emptyMap());
        if (reader instanceof ReaderView) return ((ReaderView) reader).delegate;
        List<String> files = reader.files() == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(reader.files()));
        return new Archive() {
            @Override
            List<String> files() {
                return files;
            }

            @Override
            InputStream open(String path) throws IOException, PackageException {
                try {
                    return hostStream(reader, path, cancel);
                } catch (LipException e) {
                    throw PackageException.fromHost("Cannot read " + path + " from host archive", e);
                }
            }

            @Override
            public void close() {
                try {
                    reader.close();
                } catch (IOException ignored) {
                }
            }
        };
    }

    /** An in-memory archive from exact relative paths to file bytes. */
    static Archive inMemory(Map<String, byte[]> entries) {
        Map<String, byte[]> copy = new LinkedHashMap<>();
        if (entries != null) {
            for (Map.Entry<String, byte[]> e : entries.entrySet()) {
                copy.put(e.getKey(), e.getValue() == null ? new byte[0] : e.getValue().clone());
            }
        }
        List<String> files = Collections.unmodifiableList(new ArrayList<>(copy.keySet()));
        return new Archive() {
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
                byte[] b = copy.get(path);
                return b == null ? -1 : b.length;
            }

            @Override
            Bytes window(String path) {
                byte[] b = copy.get(path);
                return b == null ? null : Bytes.of(b);
            }

            @Override
            InputStream open(String path) throws IOException {
                byte[] b = copy.get(path);
                if (b == null) throw new IOException(path + " is not in the archive");
                return new ByteArrayInputStream(b);
            }
        };
    }

    static byte[] readAll(InputStream in) throws IOException {
        return Okio.buffer(Okio.source(in)).readByteArray();
    }

    static PackageException invalid(String what, String why) {
        return new PackageException(PackageException.Kind.INVALID_PACKAGE, null, what + " is not a valid archive: " + why);
    }

    /** The archive a local path names: a directory archive, or else a ZIP archive. */
    static Archive local(File f) throws PackageException {
        return f.isDirectory() ? directory(f) : zip(f);
    }

    /**
     * The archive of a file or directory that the user gave. A large ZIP archive is copied to a temporary file of
     * {@code cacheDir} first, so that what is installed is what was checked; a small one is held in memory.
     */
    static Archive snapshot(File f, File cacheDir) throws PackageException {
        if (f.isDirectory()) return directory(f);
        if (cacheDir == null || f.length() <= Bytes.inMemory) return zip(f);
        try (InputStream in = new FileInputStream(f)) {
            byte[] head = new byte[4];
            int n = 0;
            for (int r; n < 4 && (r = in.read(head, n, 4 - n)) > 0; ) n += r;
            if (n < 4 || head[0] != 'P' || head[1] != 'K') return zip(f);
            File tmp = Bytes.spill(in, head, n, cacheDir);
            try {
                return zip(Bytes.temporary(tmp), tmp.getPath(), tmp);
            } catch (PackageException e) {
                throw invalid(f.getPath(), e.getMessage());
            }
        } catch (IOException e) {
            throw invalid(f.getPath(), String.valueOf(e.getMessage()));
        }
    }

    /** A directory archive; links are not part of it. */
    static Archive directory(File root) throws PackageException {
        List<String> files = new ArrayList<>();
        walk(root, "", files);
        return new Archive() {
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
                return new File(root, path).length();
            }

            @Override
            InputStream open(String path) throws IOException {
                return new FileInputStream(new File(root, path));
            }
        };
    }

    private static void walk(File dir, String prefix, List<String> out) throws PackageException {
        String[] names = dir.list();
        if (names == null) throw invalid(dir.getPath(), "the directory cannot be read");
        Arrays.sort(names);
        for (String name : names) {
            File f = new File(dir, name);
            if (Files.isSymbolicLink(f.toPath())) continue;
            if (name.indexOf('\\') >= 0) throw invalid(dir.getPath(), "'" + prefix + name + "' contains '\\'");
            if (f.isDirectory()) walk(f, prefix + name + "/", out);
            else if (f.isFile()) out.add(prefix + name);
        }
    }

    static Archive zip(File file) throws PackageException {
        Bytes b;
        try {
            b = Bytes.of(file);
        } catch (IOException | RuntimeException e) {
            throw invalid(file.getPath(), String.valueOf(e.getMessage()));
        }
        return zip(b, file.getPath(), file);
    }

    /** The ZIP archive in {@code b}, which it closes; {@code file} is where {@code b} is kept, or null. */
    private static Archive zip(Bytes b, String what, File file) throws PackageException {
        try {
            return new ZipArchive(b, what);
        } catch (ZipArchive.Unsupported e) {
            if (file == null) {
                b.close();
                throw invalid(what, String.valueOf(e.getMessage()));
            }
            return platformZip(b, file);
        } catch (IOException | RuntimeException e) {
            b.close();
            throw invalid(what, String.valueOf(e.getMessage()));
        }
    }

    /** An archive laid out in a way that only the ZIP reader of the platform reads. */
    private static Archive platformZip(Bytes b, File file) throws PackageException {
        ZipFile zip = null;
        try {
            zip = new ZipFile(file);
            List<String> files = new ArrayList<>();
            for (java.util.Enumeration<? extends ZipEntry> all = zip.entries(); all.hasMoreElements(); ) {
                ZipEntry e = all.nextElement();
                String name = e.getName();
                if (name.isEmpty() || name.startsWith("/") || name.indexOf('\\') >= 0 || ("/" + name + "/").contains("/../")) {
                    throw new IOException("invalid entry path '" + name + "'");
                }
                if (!e.isDirectory()) files.add(name);
            }
            ZipFile z = zip;
            List<String> list = Collections.unmodifiableList(files);
            return new Archive() {
                @Override
                List<String> files() {
                    return list;
                }

                @Override
                boolean concurrentReads() {
                    return true;
                }

                @Override
                InputStream open(String path) throws IOException {
                    ZipEntry e = z.getEntry(path);
                    if (e == null) throw new IOException(path + " is not in " + file);
                    return z.getInputStream(e);
                }

                @Override
                public void close() {
                    try {
                        z.close();
                    } catch (IOException ignored) {
                    }
                    b.close();
                }
            };
        } catch (IOException | RuntimeException e) {
            if (zip != null) try {
                zip.close();
            } catch (IOException ignored) {
            }
            b.close();
            throw invalid(file.getPath(), String.valueOf(e.getMessage()));
        }
    }

    /**
     * The ZIP archive that the file {@code path} of {@code outer} is (an embedded asset): read in place when it is
     * stored uncompressed, else copied to a temporary file that closing deletes: a {@code <N>.tmp} file of the cache
     * directory {@code cacheDir} under a name no other process uses (lip-userspace(7), "Cache"), never of the system
     * temporary directory.
     */
    static Archive nested(Archive outer, String path, String what, File cacheDir) throws PackageException {
        Bytes window;
        File tmp = null;
        try {
            window = outer.window(path);
            if (window != null) {
                try {
                    return new ZipArchive(window, what);
                } catch (ZipArchive.Unsupported e) {
                    // read from a copy
                } catch (IOException | RuntimeException e) {
                    throw new PackageException(PackageException.Kind.INVALID_PACKAGE, null, what + " is not a ZIP archive", e);
                }
            }
            Bytes.temp(cacheDir);
            try (InputStream in = outer.open(path)) {
                tmp = Bytes.spill(in, null, 0, cacheDir);
            }
        } catch (IOException e) {
            throw new PackageException(PackageException.Kind.IO, null, "Cannot read " + what + ": " + e.getMessage(), e);
        }
        try {
            Bytes b;
            try {
                b = Bytes.temporary(tmp);
            } catch (IOException e) {
                throw invalid(what, String.valueOf(e.getMessage()));
            }
            return zip(b, what, tmp);
        } catch (PackageException e) {
            throw new PackageException(PackageException.Kind.INVALID_PACKAGE, null, what + " is not a ZIP archive", e);
        }
    }
}
