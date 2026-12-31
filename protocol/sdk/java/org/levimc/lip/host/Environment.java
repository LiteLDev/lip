// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.File;
import java.net.URI;
import java.util.List;

import okhttp3.OkHttpClient;

/** What the SDK knows of the host system. Android API 28 compatible. */
public interface Environment {
    String appName();

    String userAgent();

    String platform();

    File configDir();

    File cacheDir();

    File dataDir();

    File stateDir();

    String timeZone();

    List<String> locales();

    URI proxyFor(URI url);

    String getEnv(String name);

    OkHttpClient transport();
}
