package org.levimc.lip.internal.pkgfile;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.math.BigDecimal;
import java.util.ArrayList;
import java.util.List;

/** Typed reads of members of JSON objects; a member of another type is an {@link IllegalArgumentException}. */
public final class Json {
    private Json() {
    }

    /** Whether {@code v} is the JSON number {@code n}. */
    public static boolean isNumber(JsonElement v, int n) {
        return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isNumber()
                && v.getAsBigDecimal().compareTo(BigDecimal.valueOf(n)) == 0;
    }

    public static boolean isString(JsonElement v) {
        return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isString();
    }

    public static String string(JsonObject o, String key, boolean required) {
        JsonElement v = o.get(key);
        if (v == null) {
            if (required) throw new IllegalArgumentException("'" + key + "' is missing");
            return null;
        }
        if (!isString(v)) throw new IllegalArgumentException("'" + key + "' is not a string");
        return v.getAsString();
    }

    public static JsonObject object(JsonObject o, String key) {
        JsonElement v = o.get(key);
        if (v == null) return null;
        if (!v.isJsonObject()) throw new IllegalArgumentException("'" + key + "' is not an object");
        return v.getAsJsonObject();
    }

    public static JsonArray array(JsonObject o, String key) {
        JsonElement v = o.get(key);
        if (v == null) return null;
        if (!v.isJsonArray()) throw new IllegalArgumentException("'" + key + "' is not an array");
        return v.getAsJsonArray();
    }

    /** An array of strings, or null when absent. */
    public static List<String> strings(JsonObject o, String key) {
        JsonArray a = array(o, key);
        if (a == null) return null;
        List<String> out = new ArrayList<>();
        for (JsonElement e : a) {
            if (!isString(e)) throw new IllegalArgumentException("'" + key + "' has a non-string");
            out.add(e.getAsString());
        }
        return out;
    }
}
