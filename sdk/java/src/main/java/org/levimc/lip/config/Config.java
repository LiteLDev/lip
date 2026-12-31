package org.levimc.lip.config;

import java.io.File;
import java.io.InterruptedIOException;
import java.net.URI;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Environment;
import org.levimc.lip.host.Host;
import org.levimc.lip.internal.EnvProxy;
import org.levimc.lip.internal.GithubProxyCore;
import org.levimc.lip.internal.RegionCore;

/** Operations and constants of the module {@code config} (protocol/lip-sdk.3.scd, "config"; protocol/config.toml.5.scd). */
public final class Config {
    public static final String LANGUAGE = "language";
    public static final String RUN_HOOKS = "run_hooks";
    public static final String RESTART = "restart";
    public static final String GITHUB_PROXY = "github_proxy";

    private Config() {
    }

    /**
     * Opens the configuration that {@code host.configProvider()} stores; {@code workspace} may be null when the
     * workspace scope is not used.
     */
    public static ConfigStore open(Host host, File workspace) {
        return new ConfigStore(host.configProvider(), host.reporter(), workspace);
    }

    public static String normalizeGithubProxy(String value) throws LipException {
        return GithubProxyCore.normalize(value);
    }

    public static boolean isValidGithubProxy(String value) {
        return GithubProxyCore.isValid(value);
    }

    public static String describeGithubProxy(String value, boolean configured) {
        return GithubProxyCore.describe(value, configured);
    }

    public static String effectiveGithubProxy(String value, boolean configured, boolean inMainlandChina) {
        return GithubProxyCore.effective(value, configured, () -> inMainlandChina);
    }

    public static URI rewrite(String proxy, URI url) {
        return GithubProxyCore.rewrite(proxy, url);
    }

    public static boolean probe(String proxy, Host host, Cancel cancel) throws LipException {
        ConfigStore.checkCancel(cancel);
        try {
            return new GithubProbe(host.environment()).check(proxy, cancel) == null;
        } catch (InterruptedIOException e) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the GitHub probe was cancelled", e);
        }
    }

    public static boolean isMainlandChina(String timeZone, List<String> locales) {
        return RegionCore.isMainlandChina(timeZone, locales);
    }

    public static URI proxyFromEnvironment(URI url, Environment getEnv) {
        if (url == null || getEnv == null) return null;
        EnvProxy proxy = EnvProxy.read(getEnv::getEnv);
        return proxy == null ? null : proxy.proxyFor(url);
    }
}
