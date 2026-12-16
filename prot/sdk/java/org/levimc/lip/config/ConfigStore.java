// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.config;

import java.io.File;
import java.util.List;
import java.util.function.BooleanSupplier;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Reads and writes the configuration files (prot/config.toml.5.scd): the user configuration, {@code config.toml} in the config
 * directory ({@code github_proxy}, {@code language}, {@code run_hooks}), and the workspace configuration,
 * {@code .lip/config.toml} in a workspace ({@code restart}).
 * <p>
 * A configuration file that is missing gives no key a value, and so does one that is unreadable or invalid, which is
 * also reported to {@code onIgnored}. When {@code config.toml} is missing, the user configuration is read from a
 * {@code liprc.json} of lip v0.x, which is then converted to {@code config.toml} (prot/lip-compatibility.7.scd,
 * "liprc.json"). The changes ({@link #set}, {@link #delete}) that this process makes are made one at a time: each
 * reads the file and writes it whole, atomically, with {@code format} and without the keys at their default.
 * <p>
 * Values are strings; a boolean key is read and written here as {@code "true"} or {@code "false"}.
 */
public final class ConfigStore {
    static {
        if (true) throw new UnsupportedOperationException();
    }


    /** The name of the configuration file of each scope. */
    public static final String FILE_NAME = "config.toml";

    /** The configuration file of lip v0.x in the config directory (prot/lip-compatibility.7.scd, "liprc.json"). */
    public static final String LIPRC_FILE_NAME = "liprc.json";

    /** The value of the key {@code format} of a configuration file. */
    public static final int FORMAT = 4;

    /** The user key {@code github_proxy}: a URI, or "" to reach GitHub directly; without a default. */
    public static final String GITHUB_PROXY = "github_proxy";

    /** The user key {@code language}: one of {@link #LANGUAGES}; without a default. */
    public static final String LANGUAGE = "language";

    /** The user key {@code run_hooks}: a boolean, default true. */
    public static final String RUN_HOOKS = "run_hooks";

    /** The workspace key {@code restart}: {@link #RESTART_NEVER} (the default) or {@link #RESTART_ON_FAILURE}. */
    public static final String RESTART = "restart";

    public static final String RESTART_NEVER = "never";

    public static final String RESTART_ON_FAILURE = "on-failure";

    /** The values of {@code language}: English, Simplified Chinese and Traditional Chinese. */
    public static final List<String> LANGUAGES;

    /**
     * A store over the config directory {@code configDir} (the directory of the user configuration, such as a
     * directory of the app on Android) and the workspace {@code workspaceRoot}; either may be null when its scope is
     * not used.
     */
    public ConfigStore(File configDir, File workspaceRoot) { throw new UnsupportedOperationException(); }

    /**
     * Decides whether the user is in mainland China, for {@link #effectiveGithubProxy}, such as
     * {@code () -> Region.isMainlandChina(env)}; null (the default) takes the user as not in mainland China.
     */
    public ConfigStore inMainlandChina(BooleanSupplier inMainlandChina) { throw new UnsupportedOperationException(); }

    /** The value of a key of the scope: what the file gives it, else its default; null when it has no value. */
    public String get(Scope scope, String name) throws ConfigException { throw new UnsupportedOperationException(); }

    /** Every key of the scope with its value, in the order of {@code keys}. */
    public List<Setting> list(Scope scope) throws ConfigException { throw new UnsupportedOperationException(); }

    /** Sets a key of the scope, which may be "", rewriting its file atomically; an invalid key or value changes nothing. */
    public void set(Scope scope, String name, String value) throws ConfigException { throw new UnsupportedOperationException(); }

    /** Removes a key from the file of the scope, so that it takes its default or has no value. */
    public void delete(Scope scope, String name) throws ConfigException { throw new UnsupportedOperationException(); }


    /** {@link #get(Scope, String)}, which fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired. */
    public String get(Scope scope, String name, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** {@link #list(Scope)}, which fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired. */
    public List<Setting> list(Scope scope, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** {@link #set(Scope, String, String)}, which fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired. */
    public void set(Scope scope, String name, String value, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** {@link #delete(Scope, String)}, which fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired. */
    public void delete(Scope scope, String name, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** The value of {@code github_proxy}: a URI, or "" to reach GitHub directly; null when it is not configured. */
    public String githubProxy() throws ConfigException { throw new UnsupportedOperationException(); }

    /** The proxy that the GitHub requests go through ({@link GithubProxy#effective}): "" for none. */
    public String effectiveGithubProxy() throws ConfigException { throw new UnsupportedOperationException(); }

    /** The value of {@code run_hooks}, true by default. */
    public boolean runHooks() throws ConfigException { throw new UnsupportedOperationException(); }
}
