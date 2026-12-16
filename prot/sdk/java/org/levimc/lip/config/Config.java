// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.config;

import java.io.File;
import java.net.URI;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Environment;
import org.levimc.lip.host.Host;

/** The operations of the module config (prot/lip-sdk.3.scd, "config"): the configuration of prot/config.toml.5.scd. */
public final class Config {
    /** The key {@code language}. */
    public static final String LANGUAGE = ConfigStore.LANGUAGE;
    /** The key {@code run_hooks}. */
    public static final String RUN_HOOKS = ConfigStore.RUN_HOOKS;
    /** The key {@code restart}. */
    public static final String RESTART = ConfigStore.RESTART;
    /** The key {@code github_proxy}. */
    public static final String GITHUB_PROXY = ConfigStore.GITHUB_PROXY;

    private Config() { throw new UnsupportedOperationException(); }

    /**
     * The configuration files of the two scopes: the user one below the config directory of the host
     * ({@link Environment#configDir()}), and the one of {@code workspace} (null when the workspace scope is not used).
     * Whether the user is in mainland China comes from the time zone and the locales of the host.
     */
    public static ConfigStore open(Host host, File workspace) { throw new UnsupportedOperationException(); }

    /**
     * A GitHub proxy as a user typed it, normalised (prot/config.toml.5.scd, {@code github_proxy}); fails with
     * {@code ERR_PKG_INVALID_GITHUB_PROXY} when it is not valid.
     */
    public static String normalizeGithubProxy(String value) throws LipException { throw new UnsupportedOperationException(); }

    /** Whether {@code value} is a valid value of {@code github_proxy}. */
    public static boolean isValidGithubProxy(String value) { throw new UnsupportedOperationException(); }

    /** A value of {@code github_proxy} for a log, only its scheme and host; {@code configured} false: not configured. */
    public static String describeGithubProxy(String value, boolean configured) { throw new UnsupportedOperationException(); }

    /**
     * The proxy that the GitHub requests go through: {@code value} when it is configured, else the automatic one in
     * mainland China and none ("") elsewhere.
     */
    public static String effectiveGithubProxy(String value, boolean configured, boolean inMainlandChina) { throw new UnsupportedOperationException(); }

    /** The URL of a GitHub request to {@code url} sent through {@code proxy}; null when no proxy applies. */
    public static String rewrite(String proxy, String url) { throw new UnsupportedOperationException(); }

    /**
     * Whether GitHub can be reached through {@code proxy} ("" for directly; prot/lip-tui.1.scd, "GitHub reachability"), with
     * the transport of the host. Fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fires.
     */
    public static boolean probe(String proxy, Host host, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** Whether the user is in mainland China (prot/config.toml.5.scd, "Region"), from a time zone and locales. */
    public static boolean isMainlandChina(String timeZone, List<String> locales) { throw new UnsupportedOperationException(); }

    /**
     * The proxy that the variables of prot/lip.1.scd, ENVIRONMENT, as {@code getEnv} gives them, name for {@code url}; null
     * when they name none.
     */
    public static URI proxyFromEnvironment(URI url, Environment getEnv) { throw new UnsupportedOperationException(); }
}
