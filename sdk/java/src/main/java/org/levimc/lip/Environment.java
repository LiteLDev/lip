package org.levimc.lip;

import java.io.File;
import java.util.Objects;

import okhttp3.OkHttpClient;

/**
 * What the application that embeds the SDK (the host: lip, LeviLauncher, LeviLauncher for Android) tells it about the
 * system (protocol/lip-sdk.3.scd, "Host"). The SDK reads nothing of the system by itself.
 */
public final class Environment {
    private final String appName;
    private final String userAgent;
    private final File cacheDir;
    private final OkHttpClient transport;

    public Environment(String appName, String userAgent, File cacheDir, OkHttpClient transport) {
        this.appName = appName == null ? "" : appName;
        this.userAgent = userAgent == null ? "" : userAgent;
        this.cacheDir = cacheDir;
        this.transport = transport;
    }

    /** The name of the application in the messages of the SDK, such as "LeviLauncher"; "lip" when empty. */
    public String appName() { return appName; }

    /** The User-Agent of the HTTP requests of the SDK, other than those of git ({@code git/2.0 (<appName>)}). */
    public String userAgent() { return userAgent; }

    /** The directory of the cache (lip-cache(1)), which {@link Lip#cacheClean} deletes with all it holds. */
    public File cacheDir() { return cacheDir; }

    /** The HTTP transport that sends every request of the SDK, with the proxy and the timeouts of the host. */
    public OkHttpClient transport() { return transport; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Environment)) return false;
        Environment other = (Environment) o;
        return appName.equals(other.appName) && userAgent.equals(other.userAgent)
                && Objects.equals(cacheDir, other.cacheDir) && Objects.equals(transport, other.transport);
    }

    @Override
    public int hashCode() {
        return Objects.hash(appName, userAgent, cacheDir, transport);
    }
}
