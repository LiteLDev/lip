package org.levimc.lip.sources;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.Path;
import java.nio.file.attribute.BasicFileAttributes;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

/**
 * A directory archive (lip-package(7), "Terms"): package-private implementation of {@link ArchiveSource}.
 */
final class DirectorySource implements ArchiveSource, org.levimc.lip.host.StreamArchiveReader {
    private final File root;
    private final List<String> keys;
    private final Map<String, Long> sizes = new HashMap<>();

    /** Lists the files below {@code root}. */
    public DirectorySource(File root) throws IOException {
        this.root = root;
        List<String> out = new ArrayList<>();
        walk(root, "", out);
        Collections.sort(out);
        this.keys = Collections.unmodifiableList(out);
    }

    private void walk(File dir, String prefix, List<String> out) throws IOException {
        String[] names = dir.list();
        if (names == null) throw new IOException("Cannot read the directory " + dir);
        for (String name : names) {
            File f = new File(dir, name);
            BasicFileAttributes a = Files.readAttributes(f.toPath(), BasicFileAttributes.class, LinkOption.NOFOLLOW_LINKS);
            if (a.isSymbolicLink() || a.isOther()) continue;
            if (name.indexOf('\\') >= 0) throw new IOException("'" + prefix + name + "' in " + root + " contains '\\'");
            if (a.isDirectory()) {
                walk(f, prefix + name + "/", out);
            } else if (a.isRegularFile()) {
                out.add(prefix + name);
                sizes.put(prefix + name, a.size());
            }
        }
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

    static InputStream openStream(ArchiveSource src, String file, Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled");
        }
        try {
            InputStream in = src instanceof DirectorySource ? ((DirectorySource) src).stream(file) : ((ZipSource) src).stream(file);
            return new java.io.FilterInputStream(in) {
                private void check() throws IOException {
                    if (cancel != null && cancel.isCancelled()) throw new java.io.InterruptedIOException("the operation was cancelled");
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

    static byte[] readAll(ArchiveSource src, String file, Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled");
        }
        try (InputStream in = src instanceof DirectorySource
                ? ((DirectorySource) src).stream(file)
                : ((ZipSource) src).stream(file)) {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            for (int n; (n = in.read(buf)) > 0; ) {
                if (cancel != null && cancel.isCancelled()) {
                    throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled");
                }
                out.write(buf, 0, n);
            }
            return out.toByteArray();
        } catch (IOException e) {
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, "cannot read " + file + ": " + e.getMessage(), e);
        }
    }

    InputStream stream(String key) throws IOException {
        if (!sizes.containsKey(key)) throw new IOException(key + " is not a file of " + root);
        Path p = new File(root, key).toPath();
        return new FileInputStream(p.toFile());
    }

    long size(String key) {
        Long n = sizes.get(key);
        return n == null ? -1 : n;
    }

    @Override
    public void close() {
    }
}
