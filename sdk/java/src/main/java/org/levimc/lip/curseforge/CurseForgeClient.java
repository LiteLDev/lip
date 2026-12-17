package org.levimc.lip.curseforge;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.google.gson.JsonPrimitive;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;
import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.VersionsInternal;

import java.io.IOException;
import java.math.BigDecimal;
import java.math.BigInteger;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.concurrent.TimeUnit;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import okhttp3.Call;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.Response;
import okhttp3.ResponseBody;

/** Client of the CurseForge API (prot/lip-sdk.3.scd, "curseforge"). */
public final class CurseForgeClient {
    static final String API = "https://api.curseforge.com/v1";
    static final int GAME_ID = 78022;
    static final int PAGE_SIZE = 50;
    static final int LIMIT = 10000;
    static final List<String> CLASS_SLUGS =
            Collections.unmodifiableList(Arrays.asList("addons", "maps", "worlds", "texture-packs", "scripts"));
    private static final long MAX_AGE_MS = TimeUnit.MINUTES.toMillis(10);
    private static final long TIMEOUT_MS = 20_000;
    private static final String[] TYPES = {".mcaddon", ".mcpack", ".mcworld"};
    private static final Pattern GAME_VERSION = Pattern.compile("([0-9]+)\\.([0-9]+)(?:\\.([0-9]+))?");

    private final String apiKey;
    private final OkHttpClient http;
    private final String userAgent;
    private final Object gate = new Object();
    private Set<Integer> cachedClasses;
    private long cachedClassesAtMs;

    CurseForgeClient(String apiKey, Host host) {
        this.apiKey = apiKey == null ? "" : apiKey;
        this.http = host.environment().transport();
        this.userAgent = host.environment().userAgent();
    }

    public String apiKey() {
        return apiKey;
    }

    public List<String> packages(long project, Cancel cancel) throws LipException {
        checkCancel(cancel);
        if (project <= 0) {
            throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, "invalid CurseForge project id: " + project);
        }
        String id = "curseforge.com/" + project;
        JsonElement mod = readJson(cancel, API + "/mods/" + project);
        JsonElement data = mod.isJsonObject() ? mod.getAsJsonObject().get("data") : null;
        if (data == null || !data.isJsonObject() || integer(data.getAsJsonObject().get("gameId")) != GAME_ID) {
            throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, id + " is not a project of Minecraft Bedrock");
        }
        List<SemVerCore> versions = new ArrayList<>();
        for (int index = 0; ; index += PAGE_SIZE) {
            JsonElement page = readJson(cancel, API + "/mods/" + project + "/files?index=" + index + "&pageSize=" + PAGE_SIZE);
            JsonElement files = page.isJsonObject() ? page.getAsJsonObject().get("data") : null;
            if (files == null || !files.isJsonArray()) {
                throw unavailable("CurseForge answered the files of " + id + " in a form the SDK does not read", null);
            }
            for (JsonElement f : files.getAsJsonArray()) {
                if (!f.isJsonObject() || !installable(f.getAsJsonObject())) continue;
                JsonObject o = f.getAsJsonObject();
                long fileId = integer(o.get("id"));
                if (fileId <= 0) continue;
                int releaseType = (int) integer(o.get("releaseType"));
                SemVerCore v = SemVerCore.parse(CurseForge.fileVersion(fileId, releaseType));
                if (v != null && !versions.contains(v)) versions.add(v);
            }
            if (files.getAsJsonArray().size() < PAGE_SIZE || index + 2 * PAGE_SIZE > LIMIT) break;
        }
        versions.sort(Collections.reverseOrder());
        List<String> names = new ArrayList<>(versions.size());
        for (SemVerCore v : versions) names.add(v.toString());
        return Collections.unmodifiableList(names);
    }

    public CurseForgeFeed browse(String search, int sort, int index, Cancel cancel) throws LipException {
        checkCancel(cancel);
        if (index < 0) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "index must be non-negative: " + index);
        }
        if (index >= LIMIT) {
            return new CurseForgeFeed(Collections.emptyList(), LIMIT);
        }
        Set<Integer> classes = classes(cancel);
        int field = sort > 0 ? sort : 2;
        String q = search == null ? "" : search.trim();
        String url = API + "/mods/search?gameId=" + GAME_ID + "&sortField=" + field
                + "&sortOrder=desc&index=" + index + "&pageSize=" + PAGE_SIZE;
        if (!q.isEmpty()) url += "&searchFilter=" + percentEncode(q);
        JsonElement doc = readJson(cancel, url);
        JsonElement data = doc.isJsonObject() ? doc.getAsJsonObject().get("data") : null;
        if (data == null || !data.isJsonArray()) {
            throw unavailable("CurseForge answered a search in a form the SDK does not read", null);
        }
        JsonArray page = data.getAsJsonArray();
        int count = page.size();
        long total = index + count;
        JsonElement pagination = doc.getAsJsonObject().get("pagination");
        if (count >= PAGE_SIZE && pagination != null && pagination.isJsonObject()) {
            long n = integer(pagination.getAsJsonObject().get("totalCount"));
            if (n >= 0) total = Math.min(n, LIMIT);
        } else {
            total = Math.min(total, LIMIT);
        }
        List<CurseForgeProject> items = new ArrayList<>();
        for (JsonElement p : page) {
            CurseForgeProject project = p.isJsonObject() ? project(p.getAsJsonObject(), classes) : null;
            if (project != null) items.add(project);
        }
        return new CurseForgeFeed(Collections.unmodifiableList(items), total);
    }

    Set<Integer> classes(Cancel cancel) throws LipException {
        synchronized (gate) {
            long now = System.currentTimeMillis();
            if (cachedClasses != null && now - cachedClassesAtMs < MAX_AGE_MS && cachedClassesAtMs <= now) {
                return cachedClasses;
            }
        }
        JsonElement doc = readJson(cancel, API + "/categories?gameId=" + GAME_ID + "&classesOnly=true");
        Set<Integer> out = new HashSet<>();
        JsonElement data = doc.isJsonObject() ? doc.getAsJsonObject().get("data") : null;
        if (data != null && data.isJsonArray()) {
            for (JsonElement c : data.getAsJsonArray()) {
                if (!c.isJsonObject()) continue;
                String slug = string(c.getAsJsonObject().get("slug"));
                long id = integer(c.getAsJsonObject().get("id"));
                if (slug != null && id >= 0 && id <= Integer.MAX_VALUE
                        && CLASS_SLUGS.contains(slug.toLowerCase(Locale.ROOT))) {
                    out.add((int) id);
                }
            }
        }
        Set<Integer> kept = Collections.unmodifiableSet(out);
        synchronized (gate) {
            cachedClasses = kept;
            cachedClassesAtMs = System.currentTimeMillis();
        }
        return kept;
    }

    static boolean installable(JsonObject f) {
        JsonElement available = f.get("isAvailable");
        if (available == null || !available.isJsonPrimitive() || !available.getAsJsonPrimitive().isBoolean()
                || !available.getAsBoolean()) return false;
        String url = string(f.get("downloadUrl"));
        return url != null && url.startsWith("https://") && hasType(string(f.get("fileName")));
    }

    private static boolean hasType(String name) {
        if (name == null) return false;
        for (String t : TYPES) {
            if (name.length() > t.length()
                    && name.regionMatches(true, name.length() - t.length(), t, 0, t.length())) {
                return true;
            }
        }
        return false;
    }

    static CurseForgeProject project(JsonObject p, Set<Integer> classes) {
        long id = integer(p.get("id"));
        long classId = integer(p.get("classId"));
        if (id <= 0 || classId < 0 || classId > Integer.MAX_VALUE || !classes.contains((int) classId)) return null;
        List<String> games = new ArrayList<>();
        boolean installable = false;
        JsonElement indexes = p.get("latestFilesIndexes");
        if (indexes != null && indexes.isJsonArray()) {
            for (JsonElement index : indexes.getAsJsonArray()) {
                if (!index.isJsonObject() || !hasType(string(index.getAsJsonObject().get("filename")))) continue;
                installable = true;
                String game = gameVersion(string(index.getAsJsonObject().get("gameVersion")));
                if (game != null && !games.contains(game)) games.add(game);
            }
        }
        if (!installable) return null;
        games.sort((a, b) -> VersionsInternal.compareVersions(b, a));
        Set<String> tags = new LinkedHashSet<>();
        JsonElement categories = p.get("categories");
        if (categories != null && categories.isJsonArray()) {
            for (JsonElement c : categories.getAsJsonArray()) {
                String slug = c.isJsonObject() ? string(c.getAsJsonObject().get("slug")) : null;
                if (slug != null && !slug.isEmpty()) tags.add(slug);
            }
        }
        String owner = "";
        JsonElement authors = p.get("authors");
        if (authors != null && authors.isJsonArray() && authors.getAsJsonArray().size() > 0
                && authors.getAsJsonArray().get(0).isJsonObject()) {
            String n = string(authors.getAsJsonArray().get(0).getAsJsonObject().get("name"));
            if (n != null) owner = n;
        }
        String url = "";
        JsonElement links = p.get("links");
        if (links != null && links.isJsonObject()) {
            String website = string(links.getAsJsonObject().get("websiteUrl"));
            if (website != null && website.startsWith("https://")) url = website;
        }
        String location = "curseforge.com/" + id;
        String name = string(p.get("name"));
        String summary = string(p.get("summary"));
        long downloads = integer(p.get("downloadCount"));
        String updated = string(p.get("dateModified"));
        String created = string(p.get("dateCreated"));
        return new CurseForgeProject(location, name == null ? location : name, summary == null ? "" : summary, owner,
                Collections.unmodifiableList(new ArrayList<>(tags)), Collections.unmodifiableList(games),
                downloads >= 0 ? Long.valueOf(downloads) : null, updated == null ? "" : updated,
                created == null ? "" : created, url);
    }

    static String gameVersion(String version) {
        if (version == null) return null;
        Matcher m = GAME_VERSION.matcher(version);
        if (!m.matches()) return null;
        String first = new BigInteger(m.group(1)).toString();
        String second = new BigInteger(m.group(2)).toString();
        String third = m.group(3) == null ? "0" : new BigInteger(m.group(3)).toString();
        return first.equals("1") ? "1." + second + "." + third : "1." + first + "." + second;
    }

    private JsonElement readJson(Cancel cancel, String url) throws LipException {
        String text = readText(cancel, url);
        try {
            return JsonParser.parseString(text);
        } catch (RuntimeException e) {
            throw unavailable("CurseForge answered " + url + " in a form the SDK does not read", e);
        }
    }

    private String readText(Cancel cancel, String url) throws LipException {
        if (apiKey.isEmpty()) {
            throw unavailable("there is no CurseForge API key, so CurseForge cannot be read", null);
        }
        checkCancel(cancel);
        Request.Builder rb = new Request.Builder().url(url).header("x-api-key", apiKey);
        if (userAgent != null && !userAgent.isEmpty()) rb.header("User-Agent", userAgent);
        Call call = http.newCall(rb.build());
        call.timeout().timeout(TIMEOUT_MS, TimeUnit.MILLISECONDS);
        try (Cancel.Handle ignored = cancel == null ? null : cancel.onCancel(call::cancel);
             Response r = call.execute()) {
            ResponseBody body = r.body();
            if (r.code() == 404) throw new LipException(ErrorCodes.ERR_PKG_NOT_FOUND, url + ": not found");
            if (!r.isSuccessful() || body == null) throw unavailable(url + ": HTTP " + r.code(), null);
            return new String(body.bytes(), StandardCharsets.UTF_8);
        } catch (IOException e) {
            checkCancel(cancel);
            throw unavailable("could not read " + url + ": " + e.getMessage(), e);
        }
    }

    private static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null) cancel.check();
    }

    private static LipException unavailable(String detail, Throwable cause) {
        return new LipException(ErrorCodes.ERR_PKG_INDEX_UNAVAILABLE, detail, cause);
    }

    private static String string(JsonElement v) {
        return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isString() ? v.getAsString() : null;
    }

    private static long integer(JsonElement v) {
        if (v == null || !v.isJsonPrimitive() || !v.getAsJsonPrimitive().isNumber()) return -1;
        JsonPrimitive p = v.getAsJsonPrimitive();
        try {
            BigDecimal d = p.getAsBigDecimal();
            if (d.signum() < 0 || d.stripTrailingZeros().scale() > 0) return -1;
            BigInteger bi = d.toBigInteger();
            return bi.bitLength() < 64 ? bi.longValue() : -1;
        } catch (ArithmeticException | NumberFormatException e) {
            return -1;
        }
    }

    private static String percentEncode(String s) {
        StringBuilder b = new StringBuilder();
        for (byte x : s.getBytes(StandardCharsets.UTF_8)) {
            int c = x & 0xff;
            if (c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9'
                    || c == '-' || c == '.' || c == '_' || c == '~') {
                b.append((char) c);
            } else {
                b.append('%').append("0123456789ABCDEF".charAt(c >> 4)).append("0123456789ABCDEF".charAt(c & 15));
            }
        }
        return b.toString();
    }
}
