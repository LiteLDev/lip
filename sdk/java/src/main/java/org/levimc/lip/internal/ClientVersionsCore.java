package org.levimc.lip.internal;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.google.gson.JsonPrimitive;

import java.math.BigInteger;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.regex.Pattern;

/** Internal helper for reading levimc.org client & server game version lists. */
public final class ClientVersionsCore {
    public static final String DEFAULT_BASE_URL = "https://levimc.org/api/v5/mc/";
    private static final Pattern GAME = Pattern.compile("[vV]?[0-9]+(?:\\.[0-9]+){2,3}");

    public static final class ClientVersionEntry {
        public final String version;
        public final boolean preview;
        public final long code;

        public ClientVersionEntry(String version, boolean preview, long code) {
            this.version = version;
            this.preview = preview;
            this.code = code;
        }
    }

    private ClientVersionsCore() {
    }

    public static String url(String platform) {
        return url(DEFAULT_BASE_URL, platform);
    }

    public static String url(String baseUrl, String platform) {
        String kind;
        if (isPlatform(platform, "win-x64")) kind = "gdk";
        else if (androidMember(platform) != null) kind = "android";
        else return null;
        String base = baseUrl == null || baseUrl.trim().isEmpty() ? DEFAULT_BASE_URL : baseUrl.trim();
        return base.replaceAll("/+$", "") + "/" + kind + "/versions/index.json";
    }

    public static String serverUrl(String baseUrl, String platform) {
        if (serverMember(platform) == null) return null;
        String base = baseUrl == null || baseUrl.trim().isEmpty() ? DEFAULT_BASE_URL : baseUrl.trim();
        return base.replaceAll("/+$", "") + "/bds/versions/index.json";
    }

    public static String serverMember(String platform) {
        if (isPlatform(platform, "win-x64")) return "server/win-x64";
        if (isPlatform(platform, "linux-x64")) return "server/linux-x64";
        return null;
    }

    private static boolean isPlatform(String platform, String want) {
        return platform != null && SourceChecks.asciiEqualsIgnoreCase(platform, want);
    }

    public static String androidMember(String platform) {
        if (isPlatform(platform, "android-arm64")) return "arm64-v8a";
        if (isPlatform(platform, "android-arm")) return "armeabi-v7a";
        if (isPlatform(platform, "android-x64")) return "x86_64";
        if (isPlatform(platform, "android-x86")) return "x86";
        return null;
    }

    public static String gameKey(String game) {
        if (game == null || !GAME.matcher(game).matches()) return null;
        String g = game.charAt(0) == 'v' || game.charAt(0) == 'V' ? game.substring(1) : game;
        StringBuilder out = new StringBuilder();
        for (String n : g.split("\\.", -1)) {
            if (out.length() > 0) out.append('.');
            out.append(new BigInteger(n));
        }
        return out.toString();
    }

    public static List<ClientVersionEntry> read(String platform, String json) {
        JsonElement doc;
        try {
            doc = JsonParser.parseString(json == null ? "" : json);
        } catch (RuntimeException e) {
            return Collections.emptyList();
        }
        return read(platform, doc);
    }

    public static List<ClientVersionEntry> read(String platform, JsonElement doc) {
        List<ClientVersionEntry> out = new ArrayList<>();
        if (doc == null || !doc.isJsonObject()) return out;
        JsonObject o = doc.getAsJsonObject();
        Set<String> seen = new HashSet<>();
        if (isPlatform(platform, "win-x64")) {
            add(out, seen, o.get("release"), false);
            add(out, seen, o.get("preview"), true);
        } else {
            String member = androidMember(platform);
            if (member != null) add(out, seen, o.get(member), null);
        }
        return out;
    }

    public static List<ClientVersionEntry> releases(List<ClientVersionEntry> versions) {
        List<ClientVersionEntry> out = new ArrayList<>();
        if (versions != null) for (ClientVersionEntry v : versions) if (v != null && !v.preview) out.add(v);
        return out;
    }

    private static void add(List<ClientVersionEntry> out, Set<String> seen, JsonElement list, Boolean preview) {
        if (list == null || !list.isJsonArray()) return;
        for (JsonElement e : list.getAsJsonArray()) {
            if (e == null || !e.isJsonObject()) continue;
            JsonObject o = e.getAsJsonObject();
            String version = string(o.get("version"));
            String key = gameKey(version);
            if (key == null || !seen.add(key)) continue;
            boolean p = preview != null ? preview : isTrue(o.get("beta"));
            out.add(new ClientVersionEntry(version, p, code(o.get("code"))));
        }
    }

    private static String string(JsonElement v) {
        return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isString() ? v.getAsString() : null;
    }

    private static boolean isTrue(JsonElement v) {
        return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isBoolean() && v.getAsBoolean();
    }

    private static long code(JsonElement v) {
        if (v == null || !v.isJsonPrimitive() || !v.getAsJsonPrimitive().isNumber()) return 0;
        JsonPrimitive p = v.getAsJsonPrimitive();
        try {
            java.math.BigDecimal d = p.getAsBigDecimal();
            if (d.stripTrailingZeros().scale() > 0) return 0;
            BigInteger bi = d.toBigInteger();
            return bi.bitLength() < 64 ? bi.longValue() : 0;
        } catch (ArithmeticException | NumberFormatException e) {
            return 0;
        }
    }
}
