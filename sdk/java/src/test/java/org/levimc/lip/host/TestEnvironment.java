package org.levimc.lip.host;

import java.io.File;
import java.net.URI;
import java.util.Collections;
import java.util.List;
import java.util.Map;

import okhttp3.OkHttpClient;

/** An Environment of a test host: a time zone, locales, a config and a cache directory, variables and a transport. */
public final class TestEnvironment implements Environment {
    private final String timeZone;
    private final List<String> locales;
    private File configDir, cacheDir;
    private Map<String, String> env = Collections.emptyMap();
    private OkHttpClient transport;

    public TestEnvironment(String timeZone, List<String> locales) {
        this.timeZone = timeZone;
        this.locales = locales;
    }

    /** This environment with these directories. */
    public TestEnvironment dirs(File configDir, File cacheDir) {
        this.configDir = configDir;
        this.cacheDir = cacheDir;
        return this;
    }

    /** This environment with these variables. */
    public TestEnvironment env(Map<String, String> env) {
        this.env = env;
        return this;
    }

    /** This environment with this transport. */
    public TestEnvironment transport(OkHttpClient transport) {
        this.transport = transport;
        return this;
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
    public String getEnv(String name) {
        return env.get(name);
    }

    @Override
    public OkHttpClient transport() {
        if (transport == null) transport = new OkHttpClient();
        return transport;
    }
}
