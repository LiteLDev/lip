package org.levimc.lip.engine;

import org.levimc.lip.LipException;
import org.levimc.lip.config.Scope;
import org.levimc.lip.host.Environment;
import org.levimc.lip.host.Host;

import java.io.File;
import java.net.URI;
import java.nio.file.Files;
import java.util.Collections;
import java.util.List;

import okhttp3.OkHttpClient;

/** Internal userspace config & cache directory helper for the package engine. */
final class Config {
    private final File configDir, cacheDir;

    Config(File configDir, File cacheDir) {
        this.configDir = configDir;
        this.cacheDir = cacheDir;
    }

    File cacheDir() {
        return cacheDir;
    }

    synchronized String githubProxy() {
        if (configDir == null) return null;
        try {
            Host h = new Host(null, null, null, null, new Environment() {
                @Override public String appName() { return "lip"; }
                @Override public String userAgent() { return "lip"; }
                @Override public String platform() { return ""; }
                @Override public File configDir() { return configDir; }
                @Override public File cacheDir() { return cacheDir; }
                @Override public File dataDir() { return null; }
                @Override public File stateDir() { return null; }
                @Override public String timeZone() { return ""; }
                @Override public List<String> locales() { return Collections.emptyList(); }
                @Override public URI proxyFor(URI url) { return null; }
                @Override public String getEnv(String name) { return null; }
                @Override public OkHttpClient transport() { return null; }
            });
            return org.levimc.lip.config.Config.open(h, null)
                    .get(Scope.USER, org.levimc.lip.config.Config.GITHUB_PROXY, null);
        } catch (LipException e) {
            return null;
        }
    }

    void cacheClean() throws PackageException {
        if (!delete(cacheDir)) {
            throw new PackageException(PackageException.Kind.IO, null, "Cannot delete the cache directory " + cacheDir);
        }
    }

    long cacheSize() {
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
