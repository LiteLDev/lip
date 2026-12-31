package org.levimc.lip.config;

import java.io.File;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.function.Predicate;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.ConfigProvider;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.internal.GithubProxyCore;

/**
 * Reads and changes the configuration of the two scopes, which the host stores (protocol/lip-config.1.scd;
 * protocol/config.toml.5.scd; protocol/lip-sdk.3.scd, "Host interfaces", ConfigProvider).
 */
public final class ConfigStore {
    private static final class Key {
        final String name, def, expected;
        final Predicate<String> valid;

        Key(String name, String def, Predicate<String> valid, String expected) {
            this.name = name;
            this.def = def;
            this.valid = valid;
            this.expected = expected;
        }
    }

    private static final List<Key> USER_KEYS = Arrays.asList(
            new Key(Config.GITHUB_PROXY, null, GithubProxyCore::isValid,
                    "a URL prefix like https://example.com/, or empty to reach GitHub directly"),
            new Key(Config.LANGUAGE, null, Arrays.asList("en", "zh-Hans", "zh-Hant")::contains, "en, zh-Hans or zh-Hant"),
            new Key(Config.RUN_HOOKS, "true", Arrays.asList("true", "false")::contains, "true or false"));
    private static final List<Key> WORKSPACE_KEYS = Collections.singletonList(
            new Key(Config.RESTART, "never", Arrays.asList("never", "on-failure")::contains, "never or on-failure"));

    private final ConfigProvider provider;
    private final Reporter reporter;
    private final File workspace;

    ConfigStore(ConfigProvider provider, Reporter reporter, File workspace) {
        this.provider = provider;
        this.reporter = reporter;
        this.workspace = workspace == null ? null : workspace.toPath().toAbsolutePath().normalize().toFile();
    }

    public String get(Scope scope, String key, Cancel cancel) throws LipException {
        checkCancel(cancel);
        Key k = keyOf(scope, key);
        File of = workspaceOf(scope);
        return valueOf(k, provider == null ? null : call(cancel, () -> provider.get(of, key, cancel)));
    }

    public List<Setting> list(Scope scope, Cancel cancel) throws LipException {
        checkCancel(cancel);
        File of = workspaceOf(scope);
        Map<String, String> stored = provider == null ? null : call(cancel, () -> provider.list(of, cancel));
        List<Setting> out = new ArrayList<>();
        for (Key k : keysOf(scope)) out.add(new Setting(k.name, valueOf(k, stored == null ? null : stored.get(k.name))));
        return out;
    }

    public void set(Scope scope, String key, String value, Cancel cancel) throws LipException {
        checkCancel(cancel);
        Key k = keyOf(scope, key);
        if (value == null || !k.valid.test(value)) {
            throw new LipException(
                    key.equals(Config.GITHUB_PROXY) ? ErrorCodes.ERR_PKG_INVALID_GITHUB_PROXY : ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "'" + value + "' is not a valid value of " + key + ": set " + k.expected + ", or delete the key.");
        }
        File of = workspaceOf(scope);
        requireProvider();
        call(cancel, () -> {
            provider.set(of, key, value, cancel);
            return null;
        });
    }

    public void delete(Scope scope, String key, Cancel cancel) throws LipException {
        checkCancel(cancel);
        keyOf(scope, key);
        File of = workspaceOf(scope);
        requireProvider();
        call(cancel, () -> {
            provider.delete(of, key, cancel);
            return null;
        });
    }

    static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled");
        }
    }

    private static List<Key> keysOf(Scope scope) {
        return scope == Scope.WORKSPACE ? WORKSPACE_KEYS : USER_KEYS;
    }

    private static List<String> names(Scope scope) {
        List<String> out = new ArrayList<>();
        for (Key k : keysOf(scope)) out.add(k.name);
        return out;
    }

    private static Key keyOf(Scope scope, String name) throws LipException {
        for (Key k : keysOf(scope)) if (k.name.equals(name)) return k;
        List<String> known = names(scope);
        String message = "'" + name + "' is not a key of " + scope + ", " + (known.size() == 1 ? "whose only key is " : "whose keys are ")
                + String.join(" and ", known) + ".";
        Scope other = scope == Scope.WORKSPACE ? Scope.USER : Scope.WORKSPACE;
        if (names(other).contains(name)) message += " " + name + " is a key of " + other + ".";
        throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, message);
    }

    /** The workspace argument of the provider for a scope. */
    private File workspaceOf(Scope scope) throws LipException {
        if (scope != Scope.WORKSPACE) return null;
        if (workspace == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "the workspace configuration requires a workspace");
        }
        return workspace;
    }

    private void requireProvider() throws LipException {
        if (provider == null) {
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, "the host stores no configuration");
        }
    }

    private interface HostCall<T> {
        T run() throws LipException;
    }

    /** Calls the provider, whose failure is the host's own, a cancellation excepted (lip-sdk(3), "Errors"). */
    private static <T> T call(Cancel cancel, HostCall<T> call) throws LipException {
        try {
            return call.run();
        } catch (LipException e) {
            checkCancel(cancel);
            throw e;
        }
    }

    /**
     * The value of a key when the provider gives {@code stored}: its default when that is null or not valid, which is
     * reported without the value, as it may hold credentials.
     */
    private String valueOf(Key k, String stored) {
        if (stored != null) {
            if (k.valid.test(stored)) return stored;
            reporter.warning("The configured value of " + k.name + " is not valid and is ignored.");
        }
        return k.def;
    }
}
