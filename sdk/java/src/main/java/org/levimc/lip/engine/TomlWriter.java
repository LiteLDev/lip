package org.levimc.lip.engine;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.packagefile.TomlJson;

import java.util.List;

/** Writes a JSON value as TOML: {@link TomlJson}, under the names the engine and its neighbours call. */
public final class TomlWriter {
    private TomlWriter() {
    }

    public static String document(JsonObject o) {
        return TomlJson.serialize(o);
    }

    public static String key(String k) {
        return TomlJson.quoteKey(k);
    }

    public static String path(List<String> path) {
        return TomlJson.path(path);
    }

    public static boolean isTable(JsonElement v) {
        return TomlJson.isTable(v);
    }

    public static boolean isTableArray(JsonElement v) {
        return TomlJson.isTableArray(v);
    }

    public static String inline(JsonElement v) {
        return TomlJson.inline(v);
    }

    public static String quote(String s) {
        return TomlJson.quote(s);
    }
}
