package org.levimc.lip.config;

import java.io.File;
import java.io.IOException;
import java.math.BigDecimal;
import java.nio.file.Files;
import java.nio.file.NoSuchFileException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.function.BiConsumer;
import java.util.function.BooleanSupplier;
import java.util.function.Consumer;
import java.util.function.Predicate;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;
import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.engine.TextFormats;

/**
 * Reads and writes the configuration files (config.toml(5)): the user configuration, {@code config.toml} in the config
 * directory ({@code github_proxy}, {@code language}, {@code run_hooks}), and the workspace configuration,
 * {@code .lip/config.toml} in a workspace ({@code restart}).
 * <p>
 * A configuration file that is missing gives no key a value, and so does one that is unreadable or invalid, which is
 * also reported to {@link #onIgnored}. When {@code config.toml} is missing, the user configuration is read from a
 * {@code liprc.json} of lip v0.x, which is then converted to {@code config.toml} (lip-compatibility(7),
 * "liprc.json"). The changes ({@link #set}, {@link #delete}) that this process makes are made one at a time: each
 * reads the file and writes it whole, atomically, with {@code format} and without the keys at their default.
 * <p>
 * Values are strings; a boolean key is read and written here as {@code "true"} or {@code "false"}.
 */
public final class ConfigStore {
    /** The name of the configuration file of each scope. */
    public static final String FILE_NAME = "config.toml";
    /** The configuration file of lip v0.x in the config directory (lip-compatibility(7), "liprc.json"). */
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
    public static final List<String> LANGUAGES = Collections.unmodifiableList(Arrays.asList("en", "zh-Hans", "zh-Hant"));

    private static final String FORMAT_KEY = "format";
    private static final String META_DIR = ".lip";
    /** Serialises the changes of the configuration files by this process. */
    private static final Object CHANGES = new Object();

    /** A configuration key: its default (null for none), whether it holds a boolean, and its valid values. */
    private static final class Key {
        final String name, def, expected;
        final boolean bool;
        final Predicate<String> valid;

        Key(String name, String def, boolean bool, Predicate<String> valid, String expected) {
            this.name = name;
            this.def = def;
            this.bool = bool;
            this.valid = valid;
            this.expected = expected;
        }
    }

    private static final List<Key> USER_KEYS = Arrays.asList(
            new Key(GITHUB_PROXY, null, false, GithubProxy::isValid,
                    "a URL prefix like https://example.com/, or empty to reach GitHub directly"),
            new Key(LANGUAGE, null, false, LANGUAGES::contains, "en, zh-Hans or zh-Hant"),
            new Key(RUN_HOOKS, "true", true, v -> v.equals("true") || v.equals("false"), "true or false"));
    private static final List<Key> WORKSPACE_KEYS = Collections.singletonList(
            new Key(RESTART, RESTART_NEVER, false, v -> v.equals(RESTART_NEVER) || v.equals(RESTART_ON_FAILURE),
                    RESTART_NEVER + " or " + RESTART_ON_FAILURE));

    private final File configDir, workspaceRoot;
    private boolean dryRun;
    private BooleanSupplier inMainlandChina;
    private Consumer<ConfigException> onIgnored;
    private BiConsumer<File, File> onMigrated;

    /**
     * A store over the config directory {@code configDir} (the directory of the user configuration, such as a
     * directory of the app on Android) and the workspace {@code workspaceRoot}; either may be null when its scope is
     * not used.
     */
    public ConfigStore(File configDir, File workspaceRoot) {
        this.configDir = configDir;
        this.workspaceRoot = workspaceRoot;
    }

    /** Reads a {@code liprc.json} without converting it: writes no {@code config.toml} and keeps it (lip(1), "Dry run"). */
    public ConfigStore dryRun(boolean dryRun) {
        this.dryRun = dryRun;
        return this;
    }

    /**
     * Decides whether the user is in mainland China, for {@link #effectiveGithubProxy}, such as
     * {@code () -> Region.isMainlandChina(env)}; null (the default) takes the user as not in mainland China.
     */
    public ConfigStore inMainlandChina(BooleanSupplier inMainlandChina) {
        this.inMainlandChina = inMainlandChina;
        return this;
    }

    /** Told about each configuration file (or {@code liprc.json}) that cannot be read: a {@code FILE} failure. */
    public ConfigStore onIgnored(Consumer<ConfigException> onIgnored) {
        this.onIgnored = onIgnored;
        return this;
    }

    /** Told that {@code liprc.json} (the first file) was converted to {@code config.toml} (the second). */
    public ConfigStore onMigrated(BiConsumer<File, File> onMigrated) {
        this.onMigrated = onMigrated;
        return this;
    }

    private static List<Key> keysOf(Scope scope) {
        return scope == Scope.WORKSPACE ? WORKSPACE_KEYS : USER_KEYS;
    }

    /** The configuration keys of a scope, in the order of config.toml(5). */
    public static List<String> keys(Scope scope) {
        List<String> out = new ArrayList<>();
        for (Key k : keysOf(scope)) out.add(k.name);
        return out;
    }

    /** The default of a key of a scope; null for a key without one, or that is not a key of the scope. */
    public static String defaultValue(Scope scope, String name) {
        for (Key k : keysOf(scope)) if (k.name.equals(name)) return k.def;
        return null;
    }

    /** Whether a key of a scope holds a boolean, written as {@code "true"} or {@code "false"} here. */
    public static boolean isBoolean(Scope scope, String name) {
        for (Key k : keysOf(scope)) if (k.name.equals(name)) return k.bool;
        return false;
    }

    private static Key keyOf(Scope scope, String name) throws ConfigException {
        for (Key k : keysOf(scope)) if (k.name.equals(name)) return k;
        List<String> known = keys(scope);
        String message = "'" + name + "' is not a key of " + scope + ", " + (known.size() == 1 ? "whose only key is " : "whose keys are ")
                + String.join(" and ", known) + ".";
        Scope other = scope == Scope.USER ? Scope.WORKSPACE : Scope.USER;
        if (keys(other).contains(name)) message += " " + name + " is a key of " + other + ".";
        throw new ConfigException(ConfigException.Kind.KEY, name, null, message, null);
    }

    /**
     * Checks that {@code value} is a valid value of the key {@code name} of the scope: a {@code KEY} failure for a
     * name that is not a key of the scope, a {@code VALUE} failure for a value that is not one of its values.
     */
    public static void validate(Scope scope, String name, String value) throws ConfigException {
        Key k = keyOf(scope, name);
        if (value == null || !k.valid.test(value)) {
            throw new ConfigException(ConfigException.Kind.VALUE, name, null, "'" + value + "' is not a valid value of "
                    + name + ": set " + k.expected + ", or delete the key.", null);
        }
    }

    /** The configuration file of a scope. */
    public File path(Scope scope) throws ConfigException {
        File dir = scope == Scope.WORKSPACE ? (workspaceRoot == null ? null : new File(workspaceRoot, META_DIR)) : configDir;
        if (dir == null) {
            throw new ConfigException(ConfigException.Kind.IO, null, null, scope == Scope.WORKSPACE
                    ? "the workspace is unknown" : "the config directory is unknown", null);
        }
        return new File(dir, FILE_NAME);
    }

    /** The keys of the scope that its file gives a value, with their values, in the order of config.toml(5). */
    public Map<String, String> values(Scope scope) throws ConfigException {
        return load(scope, path(scope));
    }

    /** The value of a key of the scope: what the file gives it, else its default; null when it has no value. */
    public String get(Scope scope, String name) throws ConfigException {
        Key k = keyOf(scope, name);
        String v = values(scope).get(name);
        return v != null ? v : k.def;
    }

    /** Every key of the scope with its value, in the order of {@link #keys}. */
    public List<Setting> list(Scope scope) throws ConfigException {
        Map<String, String> values = values(scope);
        List<Setting> out = new ArrayList<>();
        for (Key k : keysOf(scope)) out.add(new Setting(k.name, values.containsKey(k.name) ? values.get(k.name) : k.def));
        return out;
    }

    /** Sets a key of the scope, which may be "", rewriting its file atomically; an invalid key or value changes nothing. */
    public void set(Scope scope, String name, String value) throws ConfigException {
        validate(scope, name, value);
        synchronized (CHANGES) {
            File path = path(scope);
            Map<String, String> values = load(scope, path);
            values.put(name, value);
            save(scope, path, values);
        }
    }

    /** Removes a key from the file of the scope, so that it takes its default or has no value. */
    public void delete(Scope scope, String name) throws ConfigException {
        keyOf(scope, name);
        synchronized (CHANGES) {
            File path = path(scope);
            Map<String, String> values = load(scope, path);
            values.remove(name);
            save(scope, path, values);
        }
    }


    /** {@link #get(Scope, String)}, which fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired. */
    public String get(Scope scope, String name, Cancel cancel) throws LipException {
        checkCancel(cancel);
        return get(scope, name);
    }

    /** {@link #list(Scope)}, which fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired. */
    public List<Setting> list(Scope scope, Cancel cancel) throws LipException {
        checkCancel(cancel);
        return list(scope);
    }

    /** {@link #set(Scope, String, String)}, which fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired. */
    public void set(Scope scope, String name, String value, Cancel cancel) throws LipException {
        checkCancel(cancel);
        set(scope, name, value);
    }

    /** {@link #delete(Scope, String)}, which fails with {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired. */
    public void delete(Scope scope, String name, Cancel cancel) throws LipException {
        checkCancel(cancel);
        delete(scope, name);
    }

    static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) throw new LipException(Config.ERR_CANCELLED, "the operation was cancelled");
    }

    /** The value of {@code github_proxy}: a URI, or "" to reach GitHub directly; null when it is not configured. */
    public String githubProxy() throws ConfigException {
        return get(Scope.USER, GITHUB_PROXY);
    }

    /** The proxy that the GitHub requests go through ({@link GithubProxy#effective}): "" for none. */
    public String effectiveGithubProxy() throws ConfigException {
        String value = githubProxy();
        return GithubProxy.effective(value, value != null, inMainlandChina);
    }

    /** The value of {@code language}; null when it has none. */
    public String language() throws ConfigException {
        return get(Scope.USER, LANGUAGE);
    }

    /** The value of {@code run_hooks}, true by default. */
    public boolean runHooks() throws ConfigException {
        return !"false".equals(get(Scope.USER, RUN_HOOKS));
    }

    /** The value of {@code restart} of the workspace, {@link #RESTART_NEVER} by default. */
    public String restart() throws ConfigException {
        return get(Scope.WORKSPACE, RESTART);
    }

    private void ignored(File path, String why, Throwable cause) {
        if (onIgnored != null) {
            onIgnored.accept(new ConfigException(ConfigException.Kind.FILE, null, path.getPath(),
                    "Cannot read the configuration file " + path + ": " + why, cause));
        }
    }

    /** The keys that the file of the scope gives a value; none when it is missing, unreadable or invalid. */
    private Map<String, String> load(Scope scope, File path) throws ConfigException {
        byte[] data;
        try {
            data = Files.readAllBytes(path.toPath());
        } catch (NoSuchFileException e) {
            return scope == Scope.WORKSPACE ? new LinkedHashMap<String, String>() : migrateLiprc(path);
        } catch (IOException e) {
            ignored(path, String.valueOf(e.getMessage()), e);
            return new LinkedHashMap<>();
        }
        try {
            return parse(scope, data);
        } catch (IllegalArgumentException e) {
            ignored(path, e.getMessage(), e);
            return new LinkedHashMap<>();
        }
    }

    /**
     * Reads a configuration file of the scope: a TOML file whose {@code format} is 4 and whose configuration keys have
     * valid values; keys that are not configuration keys of the scope are ignored, whatever their value. An invalid
     * file is an {@link IllegalArgumentException} that says why.
     */
    public static Map<String, String> parse(Scope scope, byte[] data) {
        JsonObject o = TextFormats.parseToml(data);
        if (!isInteger(o.get(FORMAT_KEY), FORMAT)) {
            throw new IllegalArgumentException("its key " + FORMAT_KEY + " is missing or not " + FORMAT + "; it must be '"
                    + FORMAT_KEY + " = " + FORMAT + "'");
        }
        Map<String, String> values = new LinkedHashMap<>();
        for (Key k : keysOf(scope)) {
            JsonElement v = o.get(k.name);
            if (v == null) continue;
            JsonPrimitive p = v.isJsonPrimitive() ? v.getAsJsonPrimitive() : null;
            String value = p == null ? null : k.bool ? (p.isBoolean() ? String.valueOf(p.getAsBoolean()) : null)
                    : (p.isString() ? p.getAsString() : null);
            if (value == null || !k.valid.test(value)) {
                throw new IllegalArgumentException("its key " + k.name + " is not valid; it must be " + k.expected);
            }
            values.put(k.name, value);
        }
        return values;
    }

    private static boolean isInteger(JsonElement v, int n) {
        if (v == null || !v.isJsonPrimitive() || !v.getAsJsonPrimitive().isNumber()) return false;
        BigDecimal d = v.getAsBigDecimal();
        return d.scale() <= 0 && d.compareTo(BigDecimal.valueOf(n)) == 0;
    }

    /**
     * Reads the user configuration from {@code liprc.json} when {@code config.toml} is missing: a JSON object whose
     * {@code format_version}, when present, is 3, whose {@code github_proxy}, when a string, is the value of
     * {@code github_proxy}. Unless a dry run, it then writes that configuration as {@code config.toml} and deletes
     * {@code liprc.json}. Any other {@code liprc.json} is kept, and gives no key a value.
     */
    private Map<String, String> migrateLiprc(File configPath) throws ConfigException {
        File liprc = new File(configPath.getParentFile(), LIPRC_FILE_NAME);
        Map<String, String> values = new LinkedHashMap<>();
        byte[] data;
        try {
            data = Files.readAllBytes(liprc.toPath());
        } catch (NoSuchFileException e) {
            return values;
        } catch (IOException e) {
            ignored(liprc, String.valueOf(e.getMessage()), e);
            return values;
        }

        try {
            JsonElement root = TextFormats.parseJson(data);
            JsonElement version = root.isJsonObject() ? root.getAsJsonObject().get("format_version") : null;
            if (!root.isJsonObject() || version != null && !isInteger(version, 3)) {
                throw new IllegalArgumentException("it is not a JSON object whose format_version, when present, is 3,"
                        + " the only lip v0.x configuration that can be converted");
            }
            JsonElement proxy = root.getAsJsonObject().get(GITHUB_PROXY);
            if (proxy != null && proxy.isJsonPrimitive() && proxy.getAsJsonPrimitive().isString()) {
                values.put(GITHUB_PROXY, proxy.getAsString());
            }
        } catch (IllegalArgumentException e) {
            ignored(liprc, e.getMessage(), e);
            return new LinkedHashMap<>();
        }
        if (dryRun) return values;
        save(Scope.USER, configPath, values);
        try {
            Files.deleteIfExists(liprc.toPath());
        } catch (IOException e) {
            throw new ConfigException(ConfigException.Kind.IO, null, liprc.getPath(), "converted " + liprc + " to "
                    + configPath + " but cannot delete it: " + e.getMessage(), e);
        }
        if (onMigrated != null) onMigrated.accept(liprc, configPath);
        return values;
    }

    /**
     * Writes the file of the scope atomically, with {@code format}, without the keys at their default; writing the
     * workspace configuration creates {@code .lip} when it is missing.
     */
    private static void save(Scope scope, File path, Map<String, String> values) throws ConfigException {
        try {
            TextFormats.writeAtomically(path, content(scope, values));
        } catch (IOException e) {
            throw new ConfigException(ConfigException.Kind.IO, null, path.getPath(), "cannot write the configuration file "
                    + path + "; it was not changed: " + e.getMessage(), e);
        }
    }

    /** The content of a configuration file of the scope that gives {@code values}. */
    public static byte[] content(Scope scope, Map<String, String> values) {
        JsonObject o = new JsonObject();
        o.addProperty(FORMAT_KEY, FORMAT);
        for (Key k : keysOf(scope)) {
            String v = values.get(k.name);
            if (v == null || v.equals(k.def)) continue;
            if (k.bool) o.addProperty(k.name, v.equals("true"));
            else o.addProperty(k.name, v);
        }
        return TextFormats.writeToml(o);
    }
}
