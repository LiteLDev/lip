package org.levimc.lip.config;

import java.io.File;
import java.net.URI;
import java.util.List;

import org.levimc.lip.host.Environment;

import okhttp3.OkHttpClient;

/** An Environment of a host with a time zone and locales, and nothing else. */
final class TestEnvironment implements Environment {
    private final String timeZone;
    private final List<String> locales;

    TestEnvironment(String timeZone, List<String> locales) {
        this.timeZone = timeZone;
        this.locales = locales;
    }

    @Override
    public String appName() {
        return "test";
    }

    @Override
    public String userAgent() {
        return "test";
    }

    @Override
    public String platform() {
        return "linux-x64";
    }

    @Override
    public File configDir() {
        return null;
    }

    @Override
    public File cacheDir() {
        return null;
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
        return timeZone;
    }

    @Override
    public List<String> locales() {
        return locales;
    }

    @Override
    public URI proxyFor(URI url) {
        return null;
    }

    @Override
    public String getenv(String name) {
        return null;
    }

    @Override
    public OkHttpClient http() {
        return new OkHttpClient();
    }
}
