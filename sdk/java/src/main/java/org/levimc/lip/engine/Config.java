package org.levimc.lip.engine;

import org.levimc.lip.config.ConfigException;
import org.levimc.lip.config.ConfigStore;
import org.levimc.lip.config.GithubProxy;
import org.levimc.lip.config.Scope;

import java.io.File;
import java.io.IOException;
import java.nio.file.Files;

/**
 * Userspace (userspace 1-3): the config directory with {@code config.toml} (read and written through
 * {@link ConfigStore}; this engine uses its key {@code github_proxy}) and the cache directory.
 * On Android both are directories of the app given by it.
 */
public final class Config {
    static final String FILE = "config.toml";
    static final String LEGACY_FILE = "liprc.json";

    private final File configDir, cacheDir;

    public Config(File configDir, File cacheDir) {
        this.configDir = configDir;
        this.cacheDir = cacheDir;
    }

    public File cacheDir() {
        return cacheDir;
    }

    private ConfigStore store() {
        return new ConfigStore(configDir, null);
    }

    /**
     * The value of {@code github_proxy} (config.toml(5)): a URI, or "" when it is configured to send GitHub requests
     * directly; null when it is not configured (also when the file is missing, unreadable or invalid). A
     * {@code liprc.json} is converted first (lip-compatibility(7), "liprc.json").
     */
    public synchronized String githubProxy() {
        try {
            return store().githubProxy();
        } catch (ConfigException e) {
            return null;
        }
    }

    /** Sets {@code github_proxy}, keeping the other keys of the file; it must be an absolute https URI. */
    public synchronized void setGithubProxy(String uri) throws PackageException {
        if (uri == null || !uri.startsWith("https://") || !GithubProxy.isUri(uri)) {
            throw new PackageException(PackageException.Kind.INVALID_ARGUMENT, uri, "'" + uri + "' is not an absolute https:// URI");
        }
        change(uri);
    }

    /** Resets {@code github_proxy} to its default (not configured), keeping the other keys of the file. */
    public synchronized void deleteGithubProxy() throws PackageException {
        change(null);
    }

    private void change(String proxy) throws PackageException {
        try {
            if (proxy == null) store().delete(Scope.USER, ConfigStore.GITHUB_PROXY);
            else store().set(Scope.USER, ConfigStore.GITHUB_PROXY, proxy);
            Files.deleteIfExists(new File(configDir, LEGACY_FILE).toPath());
        } catch (ConfigException | IOException e) {
            throw new PackageException(PackageException.Kind.IO, null, "Cannot write " + FILE + ": " + e.getMessage(), e);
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
