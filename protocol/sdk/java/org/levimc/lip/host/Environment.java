// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.io.File;
import java.net.URI;
import java.util.List;

import okhttp3.OkHttpClient;

/** What the SDK knows of the host system (protocol/lip-sdk.3.scd, "Host interfaces"). Android API 28 compatible. */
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
