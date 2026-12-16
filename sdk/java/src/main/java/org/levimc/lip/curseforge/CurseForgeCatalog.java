package org.levimc.lip.curseforge;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.google.gson.JsonPrimitive;

import org.levimc.lip.LipException;
import org.levimc.lip.catalog.Catalog;
import org.levimc.lip.engine.Cancel;
import org.levimc.lip.engine.CurseForge;
import org.levimc.lip.engine.SemVer;
import org.levimc.lip.versions.Versions;

import java.io.IOException;
import java.math.BigDecimal;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.TimeUnit;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import okhttp3.Call;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.Response;
import okhttp3.ResponseBody;

/**
 * Browses CurseForge (lip-tui(1), "CurseForge") with an API key that the host gives, and keeps nothing on disk: the
 * projects of a search in an order ({@link #feed}), and the page of a project ({@link #detail}). It sends HTTPS GETs
 * with the header {@code x-api-key} to {@link #API}, following redirects, and none without a key
 * ({@link #available()}). A feed of a search in an order is kept for ten minutes ({@link #MAX_AGE_MS}), and so are the
 * classes of Minecraft Bedrock and the pages of the projects. Safe for concurrent use.
 */
public final class CurseForgeCatalog {
    /** The CurseForge API. */
    public static final String API = CurseForge.API;
    /** The id of Minecraft Bedrock on CurseForge. */
    public static final int GAME_ID = 78022;
    /** The slugs of the classes of Minecraft Bedrock whose content a server uses. */
    public static final List<String> CLASS_SLUGS =
            Collections.unmodifiableList(Arrays.asList("addons", "maps", "worlds", "texture-packs", "scripts"));
    /** How long a feed, the classes and the page of a project are kept. */
    public static final long MAX_AGE_MS = Catalog.MAX_AGE_MS;

    private static final long TIMEOUT_MS = 20_000;
    private static final String[] TYPES = {".mcaddon", ".mcpack", ".mcworld"};
    private static final Pattern GAME_VERSION = Pattern.compile("([0-9]+)\\.([0-9]+)(?:\\.([0-9]+))?");
    private static final Pattern BLOCK_END =
            Pattern.compile("<\\s*(br\\s*/?|/\\s*(p|div|li|h[1-6]|tr|ul|ol|table|blockquote|pre))\\s*>", Pattern.CASE_INSENSITIVE);
    private static final Pattern TAG = Pattern.compile("<[^>]*>");
    private static final Pattern BLANK_LINES = Pattern.compile("\n{3,}");

    private final OkHttpClient http;
    private final String apiKey;
    private final Object gate = new Object();
    private final Map<String, Kept<CurseForgeFeed>> feeds = new HashMap<>();
    private final Map<String, Kept<CurseForgeDetail>> details = new HashMap<>();
    private Kept<Set<Integer>> classes;

    private static final class Kept<T> {
        final T value;
        final long atMs;

        Kept(T value, long atMs) {
            this.value = value;
            this.atMs = atMs;
        }

        boolean fresh() {
            long now = System.currentTimeMillis();
            return now - atMs < MAX_AGE_MS && atMs <= now;
        }
    }

    /** A client that sends its requests with http and the API key apiKey (null or "": none, and no request). */
    public CurseForgeCatalog(OkHttpClient http, String apiKey) {
        if (http == null) throw new IllegalArgumentException("no HTTP client");
        this.http = http;
        this.apiKey = apiKey == null ? "" : apiKey;
    }

    /** Whether CurseForge can be read: not without an API key. */
    public boolean available() {
        return !apiKey.isEmpty();
    }

    /** Whether a package id (a variant after '#' ignored) is that of a project of CurseForge. */
    public static boolean isProject(String id) {
        if (id == null) return false;
        int hash = id.indexOf('#');
        return CurseForge.is(hash < 0 ? id : id.substring(0, hash));
    }

    /**
     * The feed of a search (trimmed) in an order, one of {@link Catalog.Search#SORTS}: relevance and popularity read
     * the same one, by popularity; updated, the last modified first; newest, the last created first.
     */
    public CurseForgeFeed feed(String search, String sort) {
        String s = search == null ? "" : search.trim();
        String o = Catalog.Search.SORT_UPDATED.equals(sort) || Catalog.Search.SORT_NEWEST.equals(sort)
                ? sort : Catalog.Search.SORT_POPULARITY;
        String key = o + "\n" + s;
        synchronized (gate) {
            Kept<CurseForgeFeed> kept = feeds.get(key);
            if (kept != null && kept.fresh()) return kept.value;
            feeds.values().removeIf(k -> !k.fresh());
            CurseForgeFeed feed = new CurseForgeFeed(this, s, o);
            feeds.put(key, new Kept<>(feed, System.currentTimeMillis()));
            return feed;
        }
    }

    /**
     * The page of a project: the versions of its packages, one for each installable file (lip-package(7),
     * "CurseForge"), and its description as text.
     *
     * @throws LipException {@code ERR_PKG_NOT_FOUND} when id is not that of a project of Minecraft Bedrock;
     *                      {@code ERR_PKG_INDEX_UNAVAILABLE} when CurseForge cannot be read;
     *                      {@code ERR_PKG_TASK_CANCELLED} when cancel fires
     */
    public CurseForgeDetail detail(Cancel cancel, String id) throws LipException {
        if (!isProject(id)) throw new LipException(LipException.ERR_PKG_NOT_FOUND, id + " is not a project of CurseForge", null);
        int hash = id.indexOf('#');
        String project = (hash < 0 ? id : id.substring(0, hash)).substring("curseforge.com/".length());
        String key = project;
        synchronized (gate) {
            Kept<CurseForgeDetail> kept = details.get(key);
            if (kept != null && kept.fresh()) return kept.value;
        }
        CurseForgeDetail d = readDetail(cancel, project);
        synchronized (gate) {
            details.values().removeIf(k -> !k.fresh());
            details.put(key, new Kept<>(d, System.currentTimeMillis()));
        }
        return d;
    }

    private CurseForgeDetail readDetail(Cancel cancel, String project) throws LipException {
        String id = "curseforge.com/" + project;
        JsonElement mod = readJson(cancel, API + "/mods/" + project);
        JsonElement data = mod.isJsonObject() ? mod.getAsJsonObject().get("data") : null;
        if (data == null || !data.isJsonObject() || integer(data.getAsJsonObject().get("gameId")) != GAME_ID) {
            throw new LipException(LipException.ERR_PKG_NOT_FOUND, id + " is not a project of Minecraft Bedrock", null);
        }
        List<SemVer> versions = new ArrayList<>();
        for (int index = 0; ; index += CurseForgeFeed.PAGE_SIZE) {
            JsonElement page = readJson(cancel, API + "/mods/" + project + "/files?index=" + index + "&pageSize="
                    + CurseForgeFeed.PAGE_SIZE);
            JsonElement files = page.isJsonObject() ? page.getAsJsonObject().get("data") : null;
            if (files == null || !files.isJsonArray()) {
                throw unavailable("CurseForge answered the files of " + id + " in a form the SDK does not read", null);
            }
            for (JsonElement f : files.getAsJsonArray()) {
                if (!f.isJsonObject() || !installable(f.getAsJsonObject())) continue;
                JsonObject o = f.getAsJsonObject();
                long fileId = integer(o.get("id"));
                if (fileId <= 0) continue;
                SemVer v = SemVer.parse(CurseForge.fileVersion(fileId, integer(o.get("releaseType"))));
                if (v != null && !versions.contains(v)) versions.add(v);
            }
            // A short page is the last one; CurseForge reads no page past its first LIMIT results.
            if (files.getAsJsonArray().size() < CurseForgeFeed.PAGE_SIZE
                    || index + 2 * CurseForgeFeed.PAGE_SIZE > CurseForgeFeed.LIMIT) break;
        }
        versions.sort(Collections.reverseOrder());
        List<String> names = new ArrayList<>();
        for (SemVer v : versions) names.add(v.toString());
        String latest = null;
        for (String v : names) {
            if (latest == null) latest = v;
            if (Versions.isStable(v)) {
                latest = v;
                break;
            }
        }
        String readme = null;
        try {
            JsonElement description = readJson(cancel, API + "/mods/" + project + "/description");
            JsonElement html = description.isJsonObject() ? description.getAsJsonObject().get("data") : null;
            String text = html != null && html.isJsonPrimitive() && html.getAsJsonPrimitive().isString() ? html.getAsString() : "";
            if (!text.isEmpty()) readme = plainText(text);
        } catch (LipException e) {
            if (LipException.ERR_PKG_TASK_CANCELLED.equals(e.code())) throw e;
            // A project whose description cannot be read still has its versions.
        }
        return new CurseForgeDetail(id, Collections.unmodifiableList(names), latest, readme);
    }

    /**
     * Whether a file is installable: its isAvailable is true, its downloadUrl starts with https:// and its fileName ends
     * with .mcaddon, .mcpack or .mcworld, compared ASCII case-insensitively (lip-package(7), "CurseForge").
     */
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
            if (name.regionMatches(true, name.length() - t.length(), t, 0, t.length())) return true;
        }
        return false;
    }

    /** The ids of the classes of Minecraft Bedrock whose content a server uses ({@link #CLASS_SLUGS}). */
    Set<Integer> classes(Cancel cancel) throws LipException {
        synchronized (gate) {
            if (classes != null && classes.fresh()) return classes.value;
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
                        && CLASS_SLUGS.contains(slug.toLowerCase(Locale.ROOT))) out.add((int) id);
            }
        }
        Set<Integer> kept = Collections.unmodifiableSet(out);
        synchronized (gate) {
            classes = new Kept<>(kept, System.currentTimeMillis());
        }
        return kept;
    }

    /** A project of a page of the search API as a feed lists it; null when the feed does not list it. */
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
        games.sort((a, b) -> Versions.compareVersions(b, a));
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
        String location = CurseForge.id(id);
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

    /**
     * A game version of CurseForge as the catalogue names it: 1.B.C for 1.B.C, 1.B.0 for 1.B, and 1.A.B for A.B and
     * A.B.C when A is not 1 (lip-package(7), "CurseForge"), the numbers without leading zeros; null for what is not
     * one.
     */
    public static String gameVersion(String version) {
        if (version == null) return null;
        Matcher m = GAME_VERSION.matcher(version);
        if (!m.matches()) return null;
        String first = number(m.group(1)), second = number(m.group(2));
        String third = m.group(3) == null ? "0" : number(m.group(3));
        return first.equals("1") ? "1." + second + "." + third : "1." + first + "." + second;
    }

    private static String number(String digits) {
        return new java.math.BigInteger(digits).toString();
    }

    /**
     * The text of HTML: its tags removed, a line break for each break and end of a block, its entities decoded, each
     * line trimmed, and no more than one empty line in a row.
     */
    public static String plainText(String html) {
        String text = BLOCK_END.matcher(html).replaceAll("\n");
        text = TAG.matcher(text).replaceAll("");
        text = decodeEntities(text).replace("\r", "");
        StringBuilder b = new StringBuilder();
        String[] lines = text.split("\n", -1);
        for (int i = 0; i < lines.length; i++) {
            if (i > 0) b.append('\n');
            b.append(lines[i].trim());
        }
        return BLANK_LINES.matcher(b.toString()).replaceAll("\n\n").trim();
    }

    private static final Pattern ENTITY = Pattern.compile("&(#[0-9]+|#[xX][0-9a-fA-F]+|[a-zA-Z]+);");
    private static final Map<String, String> NAMED = new HashMap<>();

    static {
        NAMED.put("amp", "&");
        NAMED.put("lt", "<");
        NAMED.put("gt", ">");
        NAMED.put("quot", "\"");
        NAMED.put("apos", "'");
        NAMED.put("nbsp", " ");
    }

    private static String decodeEntities(String s) {
        Matcher m = ENTITY.matcher(s);
        StringBuffer b = new StringBuffer();
        while (m.find()) {
            String e = m.group(1), r = null;
            try {
                if (e.startsWith("#x") || e.startsWith("#X")) r = new String(Character.toChars(Integer.parseInt(e.substring(2), 16)));
                else if (e.startsWith("#")) r = new String(Character.toChars(Integer.parseInt(e.substring(1))));
                else r = NAMED.get(e);
            } catch (IllegalArgumentException ignored) {
                // not a code point: kept as written
            }
            m.appendReplacement(b, Matcher.quoteReplacement(r == null ? m.group() : r));
        }
        m.appendTail(b);
        return b.toString();
    }

    /** The JSON at url of the API. */
    JsonElement readJson(Cancel cancel, String url) throws LipException {
        String text = readText(cancel, url);
        try {
            return JsonParser.parseString(text);
        } catch (RuntimeException e) {
            throw unavailable("CurseForge answered " + url + " in a form the SDK does not read", e);
        }
    }

    private String readText(Cancel cancel, String url) throws LipException {
        if (!available()) {
            throw unavailable("there is no CurseForge API key, so CurseForge cannot be read", null);
        }
        checkCancel(cancel);
        Call call = http.newCall(new Request.Builder().url(url).header("x-api-key", apiKey).build());
        call.timeout().timeout(TIMEOUT_MS, TimeUnit.MILLISECONDS);
        try (Cancel.Handle ignored = cancel == null ? null : cancel.onCancel(call::cancel);
             Response r = call.execute()) {
            ResponseBody body = r.body();
            if (r.code() == 404) throw new LipException(LipException.ERR_PKG_NOT_FOUND, url + ": not found", null);
            if (!r.isSuccessful() || body == null) throw unavailable(url + ": HTTP " + r.code(), null);
            return new String(body.bytes(), StandardCharsets.UTF_8);
        } catch (IOException e) {
            checkCancel(cancel);
            throw unavailable("could not read " + url + ": " + e.getMessage(), e);
        }
    }

    private static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(LipException.ERR_PKG_TASK_CANCELLED, "cancelled", null);
        }
    }

    /** Waits for f, failing as it does, or with {@code ERR_PKG_TASK_CANCELLED} once cancel fires. */
    static void await(CompletableFuture<Void> f, Cancel cancel) throws LipException {
        CompletableFuture<Void> stop = new CompletableFuture<>();
        try (Cancel.Handle ignored = cancel == null ? null : cancel.onCancel(() -> stop.complete(null))) {
            CompletableFuture.anyOf(f, stop).get();
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
            throw new LipException(LipException.ERR_PKG_TASK_CANCELLED, "interrupted", e);
        } catch (ExecutionException e) {
            // f failed: below
        }
        if (!f.isDone()) throw new LipException(LipException.ERR_PKG_TASK_CANCELLED, "cancelled", null);
        try {
            f.get();
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
            throw new LipException(LipException.ERR_PKG_TASK_CANCELLED, "interrupted", e);
        } catch (ExecutionException e) {
            CurseForgeFeed.unwrap(e);
        }
    }

    static LipException unavailable(String detail, Throwable cause) {
        return new LipException(LipException.ERR_PKG_INDEX_UNAVAILABLE, detail, cause);
    }

    /** A JSON string's value; null for anything else. */
    static String string(JsonElement v) {
        return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isString() ? v.getAsString() : null;
    }

    /** A JSON number that is a non-negative integer (however written), as a long; -1 for anything else. */
    static long integer(JsonElement v) {
        if (v == null || !v.isJsonPrimitive() || !v.getAsJsonPrimitive().isNumber()) return -1;
        JsonPrimitive p = v.getAsJsonPrimitive();
        try {
            BigDecimal d = p.getAsBigDecimal();
            return d.signum() < 0 ? -1 : d.longValueExact();
        } catch (ArithmeticException | NumberFormatException e) {
            return -1;
        }
    }

    /** s percent-encoded: every octet of its UTF-8 but A-Z, a-z, 0-9, '-', '.', '_' and '~'. */
    static String percentEncode(String s) {
        StringBuilder b = new StringBuilder();
        for (byte x : s.getBytes(StandardCharsets.UTF_8)) {
            int c = x & 0xff;
            if (c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '.' || c == '_' || c == '~') {
                b.append((char) c);
            } else {
                b.append('%').append("0123456789ABCDEF".charAt(c >> 4)).append("0123456789ABCDEF".charAt(c & 15));
            }
        }
        return b.toString();
    }
}
