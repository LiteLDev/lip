package org.levimc.lip.config;

import java.io.File;
import java.io.InterruptedIOException;
import java.net.URI;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.EnvProxy;
import org.levimc.lip.host.Environment;
import org.levimc.lip.host.Host;

/** The operations of the module config (lip-sdk(3), "config"): the configuration of config.toml(5). */
public final class Config {
    /** The key {@code language}. */
    public static final String LANGUAGE = ConfigStore.LANGUAGE;
    /** The key {@code run_hooks}. */
    public static final String RUN_HOOKS = ConfigStore.RUN_HOOKS;
    /** The key {@code restart}. */
    public static final String RESTART = ConfigStore.RESTART;
    /** The key {@code github_proxy}. */
    public static final String GITHUB_PROXY = ConfigStore.GITHUB_PROXY;

    static final String ERR_CANCELLED = "ERR_PKG_TASK_CANCELLED";

    private Config() {
    }

    /**
     * The configuration files of the two scopes: the user one below the config directory of the host
     * ({@link Environment#configDir()}), and the one of {@code workspace} (null when the workspace scope is not used).
     * Whether the user is in mainland China comes from the time zone and the locales of the host.
     */
    public static ConfigStore open(Host host, File workspace) {
        Environment env = host.environment();
        return new ConfigStore(env.configDir(), workspace).inMainlandChina(() -> Region.isMainlandChina(env));
    }

    /**
     * A GitHub proxy as a user typed it, normalised (config.toml(5), {@code github_proxy}); fails with
     * {@code ERR_PKG_INVALID_GITHUB_PROXY} when it is not valid.
     */
    public static String normalizeGithubProxy(String value) throws LipException {
        return GithubProxy.normalize(value);
    }

    /** Whether {@code value} is a valid value of {@code github_proxy}. */
    public static boolean isValidGithubProxy(String value) {
        return GithubProxy.isValid(value);
    }

    /** A value of {@code github_proxy} for a log, only its scheme and host; {@code configured} false: not configured. */
    public static String describeGithubProxy(String value, boolean configured) {
        return GithubProxy.describe(value, configured);
    }

    /**
     * The proxy that the GitHub requests go through: {@code value} when it is configured, else the automatic one in
     * mainland China and none ("") elsewhere.
     */
    public static String effectiveGithubProxy(String value, boolean configured, boolean inMainlandChina) {
        return GithubProxy.effective(value, configured, () -> inMainlandChina);
    }

    /** The URL of a GitHub request to {@code url} sent through {@code proxy}; null when no proxy applies. */
    public static String rewrite(String proxy, String url) {
        return GithubProxy.rewrite(proxy, url);
    }

    /**
     * Whether GitHub can be reached through {@code proxy} ("" for directly; lip-tui(1), "GitHub reachability"), with
     * the transport of the host. Fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fires.
     */
    public static boolean probe(String proxy, Host host, Cancel cancel) throws LipException {
        ConfigStore.checkCancel(cancel);
        try {
            return new GithubProbe(host.environment()).check(proxy, cancel) == null;
        } catch (InterruptedIOException e) {
            throw new LipException(ERR_CANCELLED, "the GitHub probe was cancelled", e);
        }
    }

    /** Whether the user is in mainland China (config.toml(5), "Region"), from a time zone and locales. */
    public static boolean isMainlandChina(String timeZone, List<String> locales) {
        return Region.isMainlandChina(timeZone, locales);
    }

    /**
     * The proxy that the variables of lip(1), ENVIRONMENT, as {@code getEnv} gives them, name for {@code url}; null
     * when they name none.
     */
    public static URI proxyFromEnvironment(URI url, Environment getEnv) {
        EnvProxy proxy = EnvProxy.read(getEnv::getEnv);
        return proxy == null ? null : proxy.proxyFor(url);
    }
}
