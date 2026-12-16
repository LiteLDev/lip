package org.levimc.lip.host;

import java.io.File;
import java.net.URI;
import java.util.List;

import okhttp3.OkHttpClient;

/**
 * What the application that embeds the SDK (the host: lip, LeviLauncher, LeviLauncher for Android) tells it about the
 * system (lip-sdk(3), "Host interfaces"). The SDK reads nothing of the system by itself: no time zone, locale, system
 * proxy or directory of the operating system; it asks the host through this interface.
 */
public interface Environment {
    /** The name of the application in the messages of the SDK, such as "lip" or "LeviLauncher". */
    String appName();

    /** The User-Agent of the HTTP requests of the SDK, other than those of git ({@code git/2.0 (<app>)}). */
    String userAgent();

    /** The platform of the host, such as {@code win-x64}, {@code linux-x64} or {@code android-arm64}. */
    String platform();

    /** The config directory (lip-userspace(7)): where {@code config.toml} is. */
    File configDir();

    /** The cache directory (lip-userspace(7), "Cache"). */
    File cacheDir();

    /** The data directory (lip-userspace(7)). */
    File dataDir();

    /** The state directory (lip-userspace(7)). */
    File stateDir();

    /** The IANA or Windows id of the time zone of the user, such as {@code Asia/Shanghai}; "" when unknown. */
    String timeZone();

    /**
     * The locales of the user, most preferred first, as BCP 47, POSIX or AppleLocale tags (config.toml(5),
     * "Region"); empty when unknown.
     */
    List<String> locales();

    /**
     * The proxy that a request to {@code url} goes through, such as {@code http://127.0.0.1:7890}; null when it is
     * sent directly. A host without a proxy of its own may answer with {@link EnvProxy} of {@link #getEnv}.
     */
    URI proxyFor(URI url);

    /** The value of the environment variable {@code name} as the host lets the SDK see it; null when it is unset. */
    String getEnv(String name);

    /**
     * The HTTP transport of the SDK, which sends every one of its requests, with the proxy of {@link #proxyFor} and the
     * timeouts of the host.
     */
    OkHttpClient transport();
}
