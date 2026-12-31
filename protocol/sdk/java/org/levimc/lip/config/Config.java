// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.config;

import java.io.File;
import java.net.URI;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Environment;
import org.levimc.lip.host.Host;

/** Operations and constants of the module {@code config} (protocol/lip-sdk.3.scd, "config"; protocol/config.toml.5.scd). */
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
