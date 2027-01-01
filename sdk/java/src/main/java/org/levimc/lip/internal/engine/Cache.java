package org.levimc.lip.internal.engine;

import java.io.File;
import java.nio.file.Files;

/** The cache directory of the package engine. */
final class Cache {
    private final File cacheDir;

    Cache(File cacheDir) {
        this.cacheDir = cacheDir;
    }

    File dir() {
        return cacheDir;
    }

    void clean() throws PackageException {
        if (!delete(cacheDir)) {
            throw new PackageException(PackageException.Kind.IO, null, "Cannot delete the cache directory " + cacheDir);
        }
    }

    long size() {
        return size(cacheDir);
    }

    static boolean delete(File f) {
        if (f == null) return true;
        File[] children = Files.isSymbolicLink(f.toPath()) ? null : f.listFiles();
        boolean ok = true;
        if (children != null) for (File c : children) ok &= delete(c);
        return ok & (f.delete() || !f.exists());
    }

    private static long size(File f) {
        if (f == null) return 0;
        File[] children = f.listFiles();
        if (children == null) return f.isFile() ? f.length() : 0;
        long n = 0;
        for (File c : children) n += size(c);
        return n;
    }
}
