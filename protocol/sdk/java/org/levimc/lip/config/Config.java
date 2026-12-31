// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.config;

import java.io.File;
import java.net.URI;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Environment;
import org.levimc.lip.host.Host;

/** Operations and constants of the module {@code config}. */
public final class Config {
    private Config() { throw new UnsupportedOperationException(); }

    public static final String LANGUAGE = "language";
    public static final String RUN_HOOKS = "run_hooks";
    public static final String RESTART = "restart";
    public static final String GITHUB_PROXY = "github_proxy";

    /**
     * Opens the configuration that {@code host.configProvider()} stores; {@code workspace} may be null when the
     * workspace scope is not used.
     */
    public static ConfigStore open(Host host, File workspace) { throw new UnsupportedOperationException(); }

    public static String normalizeGithubProxy(String value) throws LipException { throw new UnsupportedOperationException(); }

    public static boolean isValidGithubProxy(String value) { throw new UnsupportedOperationException(); }

    public static String describeGithubProxy(String value, boolean configured) { throw new UnsupportedOperationException(); }

    public static String effectiveGithubProxy(String value, boolean configured, boolean inMainlandChina) { throw new UnsupportedOperationException(); }

    public static URI rewrite(String proxy, URI url) { throw new UnsupportedOperationException(); }

    public static boolean probe(String proxy, Host host, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static boolean isMainlandChina(String timeZone, List<String> locales) { throw new UnsupportedOperationException(); }

    public static URI proxyFromEnvironment(URI url, Environment getEnv) { throw new UnsupportedOperationException(); }
}
