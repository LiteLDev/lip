// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.File;

import okhttp3.OkHttpClient;

/**
 * What the SDK knows of the host system. {@link #transport()} sends every HTTP request of the SDK and chooses its
 * proxy. Android API 28 compatible.
 */
public final class Environment {
    public Environment(String appName, String userAgent, File cacheDir, OkHttpClient transport) { throw new UnsupportedOperationException(); }

    public String appName() { throw new UnsupportedOperationException(); }

    public String userAgent() { throw new UnsupportedOperationException(); }

    public File cacheDir() { throw new UnsupportedOperationException(); }

    public OkHttpClient transport() { throw new UnsupportedOperationException(); }
}
