// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

import java.io.File;
import java.net.URI;
import java.util.List;

import okhttp3.OkHttpClient;

/**
 * What the application that embeds the SDK (the host: lip, LeviLauncher, LeviLauncher for Android) tells it about the
 * system (prot/lip-sdk.3.scd, "Host interfaces"). The SDK reads nothing of the system by itself: no time zone, locale, system
 * proxy or directory of the operating system; it asks the host through this interface.
 */
public interface Environment {
    /** The name of the application in the messages of the SDK, such as "lip" or "LeviLauncher". */
    String appName();

    /** The User-Agent of the HTTP requests of the SDK, other than those of git ({@code git/2.0 (<app>)}). */
    String userAgent();

    /** The platform of the host, such as {@code win-x64}, {@code linux-x64} or {@code android-arm64}. */
    String platform();

    /** The config directory (prot/lip-userspace.7.scd): where {@code config.toml} is. */
    File configDir();

    /** The cache directory (prot/lip-userspace.7.scd, "Cache"). */
    File cacheDir();

    /** The data directory (prot/lip-userspace.7.scd). */
    File dataDir();

    /** The state directory (prot/lip-userspace.7.scd). */
    File stateDir();

    /** The IANA or Windows id of the time zone of the user, such as {@code Asia/Shanghai}; "" when unknown. */
    String timeZone();

    /**
     * The locales of the user, most preferred first, as BCP 47, POSIX or AppleLocale tags (prot/config.toml.5.scd,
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
