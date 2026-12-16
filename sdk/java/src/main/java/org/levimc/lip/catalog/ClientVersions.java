package org.levimc.lip.catalog;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.google.gson.JsonPrimitive;

import org.levimc.lip.engine.Cancel;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

/**
 * The versions of the client of a platform (lip-catalog(7), "Versions of the client"): the versions of the client of
 * Minecraft that a launcher can set up on it, read from a file below a base URL, {@link #DEFAULT_BASE_URL} unless
 * another is given ({@code gdk/versions/index.json}, {@link #GDK_URL} on levimc.org, for {@code win-x64}, and
 * {@code android/versions/index.json}, {@link #ANDROID_URL}, for {@code android-arm64}, {@code android-arm},
 * {@code android-x64} and {@code android-x86}), through the HTTP cache of {@link CatalogEnv#http()} as the files of
 * the catalogue are kept.
 * Each is a {@link GameRelease}, for {@link InstallPlanner#setupTarget}. {@link Catalog#clientVersions()} gives the
 * one of a catalogue.
 */
public final class ClientVersions {
    /** The directory of levimc.org's files of the versions of the client. */
    public static final String DEFAULT_BASE_URL = "https://levimc.org/api/v5/mc/";
    /** The versions of the client for {@code win-x64} on levimc.org. */
    public static final String GDK_URL = DEFAULT_BASE_URL + "gdk/versions/index.json";
    /** The versions of the client for Android on levimc.org. */
    public static final String ANDROID_URL = DEFAULT_BASE_URL + "android/versions/index.json";

    /** A version of the client: as the file writes it, and whether it is a preview. */
    public static final class Version implements GameRelease {
        final String version;
        public String version() {
            return version;
        }
        final boolean preview;
        public boolean preview() {
            return preview;
        }
        final long code;
        /** The member {@code code} of the file for Android, when it is an integer; 0 otherwise. */
        public long code() {
            return code;
        }

        public Version(String version, boolean preview, long code) {
            this.version = version;
            this.preview = preview;
            this.code = code;
        }

        @Override
        public String versionName() {
            return version;
        }

        @Override
        public long versionCode() {
            return code;
        }

        @Override
        public boolean isBeta() {
            return preview;
        }

        @Override
        public boolean equals(Object o) {
            if (!(o instanceof Version)) return false;
            Version v = (Version) o;
            return version.equals(v.version) && preview == v.preview && code == v.code;
        }

        @Override
        public int hashCode() {
            return (version.hashCode() * 31 + (preview ? 1 : 0)) * 31 + Long.hashCode(code);
        }

        @Override
        public String toString() {
            return version + (preview ? " (preview)" : "");
        }
    }

    private final CatalogEnv env;
    private final String baseUrl;

    /** The versions of the client read from levimc.org ({@link #DEFAULT_BASE_URL}). */
    public ClientVersions(CatalogEnv env) {
        this(env, DEFAULT_BASE_URL);
    }

    /** The versions of the client read from the files below baseUrl; null or blank means {@link #DEFAULT_BASE_URL}. */
    public ClientVersions(CatalogEnv env, String baseUrl) {
        if (env == null) throw new IllegalArgumentException("no environment");
        this.env = env;
        this.baseUrl = baseUrl == null || baseUrl.trim().isEmpty() ? DEFAULT_BASE_URL : baseUrl.trim();
    }

    /** The URL of the file of the versions of the client of platform on levimc.org; null for a platform that has none. */
    public static String url(String platform) {
        return url(DEFAULT_BASE_URL, platform);
    }

    /**
     * The URL of the file of the versions of the client of platform below baseUrl (null or blank: {@link
     * #DEFAULT_BASE_URL}); null for a platform that has none.
     */
    public static String url(String baseUrl, String platform) {
        String kind;
        if (isPlatform(platform, "win-x64")) kind = "gdk";
        else if (androidMember(platform) != null) kind = "android";
        else return null;
        String base = baseUrl == null || baseUrl.trim().isEmpty() ? DEFAULT_BASE_URL : baseUrl.trim();
        return base.replaceAll("/+$", "") + "/" + kind + "/versions/index.json";
    }

    /** The URL of the file of the versions of the client of platform that this reads; null for a platform that has none. */
    public String urlOf(String platform) {
        return url(baseUrl, platform);
    }

    /** The directory of the files of the versions of the game that this reads. */
    String baseUrl() {
        return baseUrl;
    }

    private static boolean isPlatform(String platform, String want) {
        return platform != null && CatalogStrings.asciiEqualsIgnoreCase(platform, want);
    }

    /** The member of the file for Android that holds the versions of platform; null when it is not of Android. */
    static String androidMember(String platform) {
        if (isPlatform(platform, "android-arm64")) return "arm64-v8a";
        if (isPlatform(platform, "android-arm")) return "armeabi-v7a";
        if (isPlatform(platform, "android-x64")) return "x86_64";
        if (isPlatform(platform, "android-x86")) return "x86";
        return null;
    }

    /**
     * The versions of the client of platform in the file {@code json}, in its order: each that is a game of an
     * instance and is not equal to one before it ({@link LoaderDb#gamesEqual}). None for a platform without a file,
     * and for a file that is not a JSON object.
     */
    public static List<Version> read(String platform, String json) {
        JsonElement doc;
        try {
            doc = JsonParser.parseString(json == null ? "" : json);
        } catch (RuntimeException e) {
            return Collections.emptyList();
        }
        return read(platform, doc);
    }

    /** {@link #read(String, String)} of a file already parsed. */
    public static List<Version> read(String platform, JsonElement doc) {
        List<Version> out = new ArrayList<>();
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

    /** Adds the versions of the array list; preview null: each is a preview when its member beta is true. */
    private static void add(List<Version> out, Set<String> seen, JsonElement list, Boolean preview) {
        if (list == null || !list.isJsonArray()) return;
        for (JsonElement e : list.getAsJsonArray()) {
            if (e == null || !e.isJsonObject()) continue;
            JsonObject o = e.getAsJsonObject();
            String version = string(o.get("version"));
            String key = LoaderDb.gameKey(version);
            if (key == null || !seen.add(key)) continue;
            boolean p = preview != null ? preview : isTrue(o.get("beta"));
            out.add(new Version(version, p, code(o.get("code"))));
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
            return p.getAsBigDecimal().longValueExact();
        } catch (ArithmeticException | NumberFormatException e) {
            return 0;
        }
    }

    /** The versions of the client of the platform of the instances ({@link CatalogEnv#platform()}). */
    public List<Version> load(boolean refresh, Cancel c) throws CatalogException {
        return load(env.platform(), refresh, c);
    }

    /**
     * The versions of the client of platform, read through the HTTP cache; none for a platform without a file
     * ({@link #urlOf}), without a request.
     *
     * @throws CatalogException {@code ERR_PKG_INDEX_UNAVAILABLE} when neither the site nor the cache has the file,
     *                          which then has no versions; {@code ERR_PKG_TASK_CANCELLED} when c fires
     */
    public List<Version> load(String platform, boolean refresh, Cancel c) throws CatalogException {
        String url = urlOf(platform);
        if (url == null) return Collections.emptyList();
        return read(platform, env.readFile(c, url, refresh, CatalogException.ERR_PKG_INDEX_UNAVAILABLE));
    }

    /** The versions that are not previews, which a launcher can set up for a modpack (lip-catalog(7), "Setting up an instance"). */
    public static List<Version> releases(List<Version> versions) {
        List<Version> out = new ArrayList<>();
        if (versions != null) for (Version v : versions) if (v != null && !v.preview) out.add(v);
        return out;
    }
}
