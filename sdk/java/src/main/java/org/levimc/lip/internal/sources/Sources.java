package org.levimc.lip.internal.sources;

import java.io.File;
import java.io.IOException;

import org.levimc.lip.LipException;
import org.levimc.lip.StreamArchiveReader;

/** Opens the archives of {@link org.levimc.lip.Lip#openDirectory} and {@link org.levimc.lip.Lip#openZip}. */
public final class Sources {
    private Sources() {
    }

    /**
     * The directory archive at {@code path}: its regular files, in ordinal order; links and special files are left
     * out. Fails with {@code ERR_PKG_OPERATION_FAILED} when it cannot be read.
     */
    public static StreamArchiveReader directory(File path) throws LipException {
        try {
            return new DirectorySource(path);
        } catch (IOException e) {
            throw new LipException("ERR_PKG_OPERATION_FAILED", "cannot read the directory " + path + ": " + e.getMessage(), e);
        }
    }

    /**
     * The ZIP archive at {@code path}, in entry order; close it when done. Fails with
     * {@code ERR_PKG_OPERATION_FAILED} when it cannot be read or is not a valid ZIP archive.
     */
    public static StreamArchiveReader zip(File path) throws LipException {
        try {
            return ZipSource.open(path);
        } catch (IOException e) {
            throw new LipException("ERR_PKG_OPERATION_FAILED", "cannot read the ZIP archive " + path + ": " + e.getMessage(), e);
        }
    }
}
