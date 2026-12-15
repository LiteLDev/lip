package org.levimc.lip;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

import java.math.BigDecimal;
import java.util.Map;

/**
 * Whether two JSON values are the same value, as the fixtures compare them: objects with the same members in any
 * order, arrays element by element, and numbers by value: integers of 64 bits exactly, any other number as the
 * double nearest to it, since a fixture writes a float as the shortest text that reads back as its double.
 */
public final class JsonSame {
    private JsonSame() {
    }

    public static boolean same(JsonElement a, JsonElement b) {
        if (a == null || b == null) return a == b;
        if (a.isJsonNull() || b.isJsonNull()) return a.isJsonNull() && b.isJsonNull();
        if (a.isJsonObject()) {
            if (!b.isJsonObject()) return false;
            JsonObject x = a.getAsJsonObject(), y = b.getAsJsonObject();
            if (x.size() != y.size()) return false;
            for (Map.Entry<String, JsonElement> e : x.entrySet()) {
                if (!y.has(e.getKey()) || !same(e.getValue(), y.get(e.getKey()))) return false;
            }
            return true;
        }
        if (a.isJsonArray()) {
            if (!b.isJsonArray()) return false;
            JsonArray x = a.getAsJsonArray(), y = b.getAsJsonArray();
            if (x.size() != y.size()) return false;
            for (int i = 0; i < x.size(); i++) if (!same(x.get(i), y.get(i))) return false;
            return true;
        }
        if (!b.isJsonPrimitive()) return false;
        JsonPrimitive x = a.getAsJsonPrimitive(), y = b.getAsJsonPrimitive();
        if (x.isNumber() != y.isNumber() || x.isString() != y.isString() || x.isBoolean() != y.isBoolean()) return false;
        if (!x.isNumber()) return x.equals(y);
        BigDecimal p = x.getAsBigDecimal(), q = y.getAsBigDecimal();
        if (isInteger(p) && isInteger(q)) return p.compareTo(q) == 0;
        return p.doubleValue() == q.doubleValue();
    }

    /** Whether {@code d} is an integer of 64 bits, which a TOML integer is. */
    private static boolean isInteger(BigDecimal d) {
        if (d.signum() != 0 && d.stripTrailingZeros().scale() > 0) return false;
        return d.compareTo(LONG_MIN) >= 0 && d.compareTo(LONG_MAX) <= 0;
    }

    private static final BigDecimal LONG_MIN = BigDecimal.valueOf(Long.MIN_VALUE), LONG_MAX = BigDecimal.valueOf(Long.MAX_VALUE);
}
