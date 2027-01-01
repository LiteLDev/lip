// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.config;

import java.net.URI;
import java.util.List;

import org.levimc.lip.LipException;

/** Operations of the module {@code config}. */
public final class Config {
    private Config() { throw new UnsupportedOperationException(); }

    public static String normalizeGithubProxy(String value) throws LipException { throw new UnsupportedOperationException(); }

    public static boolean isValidGithubProxy(String value) { throw new UnsupportedOperationException(); }

    public static URI rewrite(String proxy, URI url) { throw new UnsupportedOperationException(); }

    public static boolean isMainlandChina(String timeZone, List<String> locales) { throw new UnsupportedOperationException(); }
}
