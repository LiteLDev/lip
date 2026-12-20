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
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.internal.GithubProxyCore;
import org.levimc.lip.internal.toml.TextFormats;
import org.levimc.lip.internal.toml.TomlJson;

/** Reads and writes user and workspace configuration files (protocol/lip-config.1.scd; protocol/config.toml.5.scd). */
public final class ConfigStore {
    static final String FILE_NAME = "config.toml";
    static final String LIPRC_FILE_NAME = "liprc.json";
    static final int FORMAT = 4;

    static final String GITHUB_PROXY = Config.GITHUB_PROXY;
    static final String LANGUAGE = Config.LANGUAGE;
    static final String RUN_HOOKS = Config.RUN_HOOKS;
    static final String RESTART = Config.RESTART;
    static final String RESTART_NEVER = "never";
    static final String RESTART_ON_FAILURE = "on-failure";
    static final List<String> LANGUAGES = Collections.unmodifiableList(Arrays.asList("en", "zh-Hans", "zh-Hant"));

    private static final String FORMAT_KEY = "format";
    private static final String META_DIR = ".lip";
    private static final Object CHANGES = new Object();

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
            new Key(GITHUB_PROXY, null, false, GithubProxyCore::isValid,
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

    ConfigStore(File configDir, File workspaceRoot) {
        this.configDir = configDir;
        this.workspaceRoot = workspaceRoot;
    }

    ConfigStore dryRun(boolean dryRun) {
        this.dryRun = dryRun;
        return this;
    }

    ConfigStore inMainlandChina(BooleanSupplier inMainlandChina) {
        this.inMainlandChina = inMainlandChina;
        return this;
    }

    ConfigStore onIgnored(Consumer<ConfigException> onIgnored) {
        this.onIgnored = onIgnored;
        return this;
    }

    ConfigStore onMigrated(BiConsumer<File, File> onMigrated) {
        this.onMigrated = onMigrated;
        return this;
    }

    private static List<Key> keysOf(Scope scope) {
        return scope == Scope.WORKSPACE ? WORKSPACE_KEYS : USER_KEYS;
    }

    static List<String> keys(Scope scope) {
        List<String> out = new ArrayList<>();
        for (Key k : keysOf(scope)) out.add(k.name);
        return out;
    }

    static String defaultValue(Scope scope, String name) {
        for (Key k : keysOf(scope)) if (k.name.equals(name)) return k.def;
        return null;
    }

    static boolean isBoolean(Scope scope, String name) {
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

    static void validate(Scope scope, String name, String value) throws ConfigException {
        Key k = keyOf(scope, name);
        if (value == null || !k.valid.test(value)) {
            throw new ConfigException(ConfigException.Kind.VALUE, name, null, "'" + value + "' is not a valid value of "
                    + name + ": set " + k.expected + ", or delete the key.", null);
        }
    }

    File path(Scope scope) throws ConfigException {
        File dir = scope == Scope.WORKSPACE ? (workspaceRoot == null ? null : new File(workspaceRoot, META_DIR)) : configDir;
        if (dir == null) {
            throw new ConfigException(ConfigException.Kind.IO, null, null, scope == Scope.WORKSPACE
                    ? "the workspace is unknown" : "the config directory is unknown", null);
        }
        return new File(dir, FILE_NAME);
    }

    Map<String, String> values(Scope scope) throws ConfigException {
        return load(scope, path(scope));
    }

    String get(Scope scope, String name) throws ConfigException {
        Key k = keyOf(scope, name);
        String v = values(scope).get(name);
        return v != null ? v : k.def;
    }

    List<Setting> list(Scope scope) throws ConfigException {
        Map<String, String> values = values(scope);
        List<Setting> out = new ArrayList<>();
        for (Key k : keysOf(scope)) out.add(new Setting(k.name, values.containsKey(k.name) ? values.get(k.name) : k.def));
        return out;
    }

    void set(Scope scope, String name, String value) throws ConfigException {
        validate(scope, name, value);
        synchronized (CHANGES) {
            File path = path(scope);
            Map<String, String> values = load(scope, path);
            values.put(name, value);
            save(scope, path, values);
        }
    }

    void delete(Scope scope, String name) throws ConfigException {
        keyOf(scope, name);
        synchronized (CHANGES) {
            File path = path(scope);
            Map<String, String> values = load(scope, path);
            values.remove(name);
            save(scope, path, values);
        }
    }

    public String get(Scope scope, String key, Cancel cancel) throws LipException {
        checkCancel(cancel);
        return get(scope, key);
    }

    public List<Setting> list(Scope scope, Cancel cancel) throws LipException {
        checkCancel(cancel);
        return list(scope);
    }

    public void set(Scope scope, String key, String value, Cancel cancel) throws LipException {
        checkCancel(cancel);
        set(scope, key, value);
    }

    public void delete(Scope scope, String key, Cancel cancel) throws LipException {
        checkCancel(cancel);
        delete(scope, key);
    }

    static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled");
        }
    }

    String githubProxy() throws ConfigException {
        return get(Scope.USER, GITHUB_PROXY);
    }

    String effectiveGithubProxy() throws ConfigException {
        String value = githubProxy();
        return GithubProxyCore.effective(value, value != null, inMainlandChina);
    }

    String language() throws ConfigException {
        return get(Scope.USER, LANGUAGE);
    }

    boolean runHooks() throws ConfigException {
        return !"false".equals(get(Scope.USER, RUN_HOOKS));
    }

    String restart() throws ConfigException {
        return get(Scope.WORKSPACE, RESTART);
    }

    private void ignored(File path, String why, Throwable cause) {
        if (onIgnored != null) {
            onIgnored.accept(new ConfigException(ConfigException.Kind.FILE, null, path.getPath(),
                    "Cannot read the configuration file " + path + ": " + why, cause));
        }
    }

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

    static Map<String, String> parse(Scope scope, byte[] data) {
        JsonObject o = TomlJson.parse(data);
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

    private static void save(Scope scope, File path, Map<String, String> values) throws ConfigException {
        try {
            TextFormats.writeAtomically(path, content(scope, values));
        } catch (IOException e) {
            throw new ConfigException(ConfigException.Kind.IO, null, path.getPath(), "cannot write the configuration file "
                    + path + "; it was not changed: " + e.getMessage(), e);
        }
    }

    static byte[] content(Scope scope, Map<String, String> values) {
        JsonObject o = new JsonObject();
        o.addProperty(FORMAT_KEY, FORMAT);
        for (Key k : keysOf(scope)) {
            String v = values.get(k.name);
            if (v == null || v.equals(k.def)) continue;
            if (k.bool) o.addProperty(k.name, v.equals("true"));
            else o.addProperty(k.name, v);
        }
        return TomlJson.serializeToUtf8Bytes(o);
    }
}
