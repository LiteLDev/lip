package org.levimc.lip.engine;

import org.levimc.lip.config.ConfigException;
import org.levimc.lip.config.ConfigStore;

import java.io.File;
import java.nio.file.Files;

/**
 * Userspace (userspace 1-3): the config directory with {@code config.toml} (read and written through
 * {@link ConfigStore} only; this engine reads its key {@code github_proxy}) and the cache directory.
 * On Android both are directories of the app given by it.
 */
public final class Config {
    private final File configDir, cacheDir;

    public Config(File configDir, File cacheDir) {
        this.configDir = configDir;
        this.cacheDir = cacheDir;
    }

    public File cacheDir() {
        return cacheDir;
    }

    /**
     * The value of {@code github_proxy} that the operations of the engine use (config.toml(5)), read through
     * {@link ConfigStore}, the one access to the configuration files: a URI, or "" when it is configured to send GitHub
     * requests directly; null when it is not configured (also when the file is missing, unreadable or invalid).
     */
    synchronized String githubProxy() {
        try {
            return new ConfigStore(configDir, null).githubProxy();
        } catch (ConfigException e) {
            return null;
        }
    }

    /** Deletes the whole cache directory (cli 5.9). */
    public void cacheClean() throws PackageException {
        if (!delete(cacheDir)) {
            throw new PackageException(PackageException.Kind.IO, null, "Cannot delete the cache directory " + cacheDir);
        }
    }

    /** Bytes of the regular files in the cache directory. */
    public long cacheSize() {
        return size(cacheDir);
    }

    /** Deletes f and everything below it, not following symbolic links; true when nothing is left. */
    public static boolean delete(File f) {
        File[] children = Files.isSymbolicLink(f.toPath()) ? null : f.listFiles();
        boolean ok = true;
        if (children != null) for (File c : children) ok &= delete(c);
        return ok & (f.delete() || !f.exists());
    }

    private static long size(File f) {
        File[] children = f.listFiles();
        if (children == null) return f.isFile() ? f.length() : 0;
        long n = 0;
        for (File c : children) n += size(c);
        return n;
    }
}
