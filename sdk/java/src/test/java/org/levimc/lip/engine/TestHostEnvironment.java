package org.levimc.lip.engine;

import java.io.File;
import java.net.URI;
import java.util.Collections;
import java.util.List;

import org.levimc.lip.host.Environment;

import okhttp3.OkHttpClient;

/** The Environment of a test host: its config and cache directories and its HTTP client, and nothing else. */
final class TestHostEnvironment implements Environment {
    private final File configDir, cacheDir;
    private final OkHttpClient http;

    TestHostEnvironment(File configDir, File cacheDir, OkHttpClient http) {
        this.configDir = configDir;
        this.cacheDir = cacheDir;
        this.http = http;
    }

    @Override
    public String appName() {
        return "lip";
    }

    @Override
    public String userAgent() {
        return "test";
    }

    @Override
    public String platform() {
        return "android-arm64";
    }

    @Override
    public File configDir() {
        return configDir;
    }

    @Override
    public File cacheDir() {
        return cacheDir;
    }

    @Override
    public File dataDir() {
        return null;
    }

    @Override
    public File stateDir() {
        return null;
    }

    @Override
    public String timeZone() {
        return "";
    }

    @Override
    public List<String> locales() {
        return Collections.emptyList();
    }

    @Override
    public URI proxyFor(URI url) {
        return null;
    }

    @Override
    public String getEnv(String name) {
        return null;
    }

    @Override
    public OkHttpClient transport() {
        return http;
    }
}
