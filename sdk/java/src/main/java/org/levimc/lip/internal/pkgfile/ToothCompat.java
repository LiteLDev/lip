package org.levimc.lip.internal.pkgfile;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonNull;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.toml.TextFormats;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * Reads a {@code tooth.json} of format 1, 2 or 3 (lip v0.x) as the package file it stands for in an environment
 * (protocol/lip-compatibility.7.scd, "tooth.json"). Formats 1 and 2 are first upgraded to format 3 as lip v0.37.0 does; a
 * format 3 file has its templates rendered with its own top-level members. Values are written as lip v0.37.0 writes
 * them back: dependency ranges as Semver.NET writes them ("^0.22.3" is "~0.22.3"), globs as DotNet.Glob writes them
 * ("[" is "[[]"). Failures are {@link IllegalArgumentException}: the archive is then not a package.
 */
public final class ToothCompat {
    /** The name of the file. */
    public static final String FILE_NAME = "tooth.json";
    private static final String FORMAT_UUID = "289f771f-2c9a-4d73-9f3f-8492495a924d";
    private static final Pattern TAG = Pattern.compile("[a-z0-9-]+(:[a-z0-9-]+)?");
    private static final Pattern V2_TEMPLATE = Pattern.compile("\\$\\(([^)]+?)\\)");
    private static final String[] SCRIPTS = {"pre_install", "install", "post_install", "pre_uninstall", "uninstall", "post_uninstall"};

    private ToothCompat() {
    }

    /** The package file (format 4) that {@code toothJson} stands for in (side, platform). */
    public static JsonObject derive(byte[] toothJson, String side, String platform, String tagVersion) {
        if (!side.equals("server") && !side.equals("client")) {
            throw new IllegalArgumentException("compat: side \"" + side + "\" is neither \"server\" nor \"client\"");
        }
        JsonElement root = TextFormats.parseJson(toothJson);
        if (!root.isJsonObject()) throw new IllegalArgumentException("not a JSON object");
        JsonObject t = format3(root.getAsJsonObject());
        String version = tagVersion != null ? tagVersion : looseVersion(Json.string(t, "version", true));
        JsonObject out = new JsonObject();
        out.addProperty("format", 4);
        out.addProperty("id", Json.string(t, "tooth", true));
        out.addProperty("version", version);
        JsonObject info = obj(t, "info");
        if (info != null) out.add("info", info(info));
        JsonObject variants = new JsonObject();
        List<JsonObject> all = objects(t, "variants");
        for (String label : labels(all)) {
            // A label of the client build ("client", "client_<y>") is no variant of the server (lip-compatibility(7)).
            if (side.equals("server") && isClientBuildLabel(label)) continue;
            List<JsonObject> selected = new ArrayList<>();
            for (JsonObject v : all) {
                String p = str(v, "platform");
                if (str(v, "label").equals(label) && (p.isEmpty() || platformMatches(p, platform))) selected.add(v);
            }
            JsonObject entry = selected.isEmpty() ? null : entry(selected, side, platform, null, "");
            if (entry != null) {
                JsonArray entries = new JsonArray();
                entries.add(entry);
                variants.add(label, entries);
            }
        }
        out.add("variants", variants);
        return out;
    }

    /**
     * The info of a package file for the info of format 3: its members as they are, with "avatar_url" as "logo" when
     * it starts with "https://" and dropped otherwise.
     */
    public static JsonObject info(JsonObject info) {
        JsonObject i = new JsonObject();
        copy(info, i, "name");
        copy(info, i, "description");
        if (info.has("tags") && !info.get("tags").isJsonNull()) i.add("tags", stringArray(list(info, "tags")));
        String avatar = opt(info, "avatar_url");
        if (avatar != null && avatar.startsWith("https://")) i.addProperty("logo", avatar);
        return i;
    }

    /** Whether a label of a tooth.json holds the build for the client: "client", or "client_" and more. */
    public static boolean isClientBuildLabel(String label) {
        return label.equals("client") || label.startsWith("client_") && label.length() > "client_".length();
    }

    private static LinkedHashSet<String> labels(List<JsonObject> variants) {
        LinkedHashSet<String> labels = new LinkedHashSet<>();
        for (JsonObject v : variants) labels.add(str(v, "label"));
        return labels;
    }

    /**
     * Variants of a label that cannot be merged: two of them declare the same dependency, or ({@link #script}) set
     * the same kind of script. lip v0.37.0 failed on them too.
     */
    public static final class MergeConflict extends IllegalArgumentException {
        private static final long serialVersionUID = 1L;

        final boolean script;

        MergeConflict(String message, boolean script) {
            super(message);
            this.script = script;
        }

        /** Why the variants could not be merged, in words for the user. */
        public String reason() {
            return script ? "more than one of them sets the same kind of script"
                    + " (pre_install, install, post_install, pre_uninstall, uninstall or post_uninstall)"
                    : "more than one of them declares the same dependency";
        }
    }

    /**
     * Merges the selected format 3 variants of one label into one entry (null: no variant, as an asset has the type
     * tar, tgz or uncompressed). Placements and globs that are not valid in a package file are left out; notes, when
     * given, tell about them and about a dropped variant, each prefixed by field.
     */
    public static JsonObject entry(List<JsonObject> selected, String side, String platform, List<String> notes,
                            String field) {
        JsonObject e = new JsonObject();
        e.addProperty("side", side);
        e.addProperty("platform", platform);
        JsonObject deps = new JsonObject();
        JsonArray assets = new JsonArray(), preserve = new JsonArray(), purge = new JsonArray();
        Map<String, List<String>> scripts = new LinkedHashMap<>();
        for (JsonObject v : selected) {
            noNull(v, "dependencies", "assets", "preserve_files", "remove_files", "scripts");
            JsonObject d = Json.object(v, "dependencies");
            for (String k : d == null ? new LinkedHashSet<String>() : d.keySet()) {
                if (PackageFileParser.isFakeDependency(k)) {
                    if (!PackageFileParser.isDefinedFakeDependency(k)) continue;
                    String fakeVal = Json.string(d, k, true);
                    if (PackageFileParser.checkFakeDependency(k, fakeVal) != null) {
                        throw new IllegalArgumentException("dependency " + k);
                    }
                    if (deps.has(k)) throw new MergeConflict("variants labeled the same both depend on " + k, false);
                    deps.addProperty(k, fakeVal);
                    continue;
                }
                if (deps.has(k)) throw new MergeConflict("variants labeled the same both depend on " + k, false);
                deps.addProperty(k, SemVerCore.Range.parse(Json.string(d, k, true)).toString());
            }
            List<JsonObject> assetList = objects(v, "assets");
            for (int i = 0; i < assetList.size(); i++) {
                JsonObject a = assetList.get(i);
                String type = Json.string(a, "type", true);
                if (!type.equals("self") && !type.equals("zip")) { // tar, tgz, uncompressed
                    if (notes != null) {
                        notes.add(field + ".assets[" + i + "]: " + PackageFileParser.FILE_NAME + " has no asset type \""
                                + type + "\", so the variant has no entry here. Publish its files as a ZIP archive and"
                                + " use an asset of type \"zip\".");
                    }
                    return null;
                }
                noNull(a, type.equals("zip") ? "urls" : "type", "placements");
                JsonObject asset = new JsonObject();
                asset.addProperty("type", type);
                if (type.equals("zip")) asset.add("urls", stringArray(list(a, "urls")));
                JsonArray place = new JsonArray();
                for (JsonObject p : objects(a, "placements")) {
                    String[] sd = placement(Json.string(p, "type", true), str(p, "src"), str(p, "dest"));
                    if (PackageFileParser.checkPlace(sd[0], sd[1]) != null) {
                        if (notes != null) {
                            notes.add(field + ".assets[" + i + "]: the placement '" + str(p, "src") + "' -> '"
                                    + str(p, "dest") + "' becomes '" + sd[0] + "' -> '" + sd[1] + "', which is not valid"
                                    + " in " + PackageFileParser.FILE_NAME + "; it was left out.");
                        }
                        continue;
                    }
                    JsonObject o = new JsonObject();
                    o.addProperty("src", sd[0]);
                    o.addProperty("dest", sd[1]);
                    place.add(o);
                }
                if (place.size() > 0) asset.add("place", place);
                assets.add(asset);
            }
            for (String p : globs(v, "preserve_files")) {
                p = p.replace('\\', '/');
                addGlob(preserve, p.contains("/") ? p : "**/" + p, notes, field + ".preserve_files");
            }
            for (String p : globs(v, "remove_files")) {
                p = p.replace('\\', '/');
                addGlob(purge, p, notes, field + ".remove_files");
                if (!p.endsWith("/")) addGlob(purge, p + "/", notes, field + ".remove_files");
            }
            JsonObject s = Json.object(v, "scripts");
            if (s != null) noNull(s, SCRIPTS);
            for (String key : SCRIPTS) {
                List<String> cmds = s == null ? new ArrayList<String>() : list(s, key);
                if (cmds.isEmpty()) continue;
                if (scripts.containsKey(key)) throw new MergeConflict("variants labeled the same both have " + key + " scripts", true);
                scripts.put(key, cmds);
            }
        }
        if (deps.size() > 0) e.add("deps", deps);
        if (assets.size() > 0) e.add("assets", assets);
        if (preserve.size() > 0) e.add("preserve", preserve);
        if (purge.size() > 0) e.add("purge", purge);
        JsonObject hooks = new JsonObject();
        hook(hooks, "pre_install", scripts, "pre_install");
        hook(hooks, "post_install", scripts, "install", "post_install");
        hook(hooks, "pre_uninstall", scripts, "pre_uninstall", "uninstall");
        hook(hooks, "post_uninstall", scripts, "post_uninstall");
        if (hooks.size() > 0) e.add("hooks", hooks);
        return e;
    }

    private static void hook(JsonObject hooks, String key, Map<String, List<String>> scripts, String... from) {
        List<String> all = new ArrayList<>();
        for (String f : from) if (scripts.containsKey(f)) all.addAll(scripts.get(f));
        if (!all.isEmpty()) hooks.add(key, stringArray(all));
    }

    private static void addGlob(JsonArray globs, String g, List<String> notes, String field) {
        if (Glob.isValid(g)) {
            globs.add(g);
        } else if (notes != null) {
            notes.add(field + ": the pattern '" + g + "' is not a valid glob of " + PackageFileParser.FILE_NAME
                    + "; it was left out.");
        }
    }

    /** compatibility 2: a placement as (src, dest) of a package file. */
    static String[] placement(String type, String src, String dest) {
        src = normalize(src);
        dest = normalize(dest);
        if (type.equals("dir")) return new String[] {dir(src), dir(dest)};
        if (Glob.hasMeta(src)) return new String[] {src, dir(dest)};
        return new String[] {src, dest};
    }

    private static String dir(String path) {
        return path.isEmpty() ? "" : path + "/";
    }

    /** '\' to '/', empty and "." segments removed. */
    public static String normalize(String path) {
        StringBuilder b = new StringBuilder();
        for (String s : path.replace('\\', '/').split("/")) {
            if (s.isEmpty() || s.equals(".")) continue;
            if (b.length() > 0) b.append('/');
            b.append(s);
        }
        return b.toString();
    }

    /**
     * Whether a tooth.json platform pattern matches the platform (RID) as DotNet.Glob 3.1 (lip v0.37.0) matches
     * it: '*' and '?' match characters other than '/' and '\\', "**" matches one or more characters at
     * the end and nothing elsewhere (on separator-free RIDs); a class starting with a letter or digit
     * followed by '-' is the range of its first two characters ("[a-zA-Z]" is a-z); any other class is a
     * list of characters, its first one taken literally; "]]" is a literal ']'; '!' negates.
     */
    public static boolean platformMatches(String pattern, String platform) {
        StringBuilder re = new StringBuilder();
        for (int i = 0; i < pattern.length(); i++) {
            char c = pattern.charAt(i);
            if (c == '*' && pattern.startsWith("*", i + 1)) re.append(++i + 1 == pattern.length() ? "(?s:.+)" : "");
            else if (c == '*') re.append("[^/\\\\]*");
            else if (c == '?') re.append("[^/\\\\]");
            else if (c == '/' || c == '\\') re.append("[/\\\\]");
            else if (c != '[') re.append(Pattern.quote(String.valueOf(c)));
            else {
                boolean negate = i + 1 < pattern.length() && pattern.charAt(i + 1) == '!';
                int k = negate ? i + 2 : i + 1;
                boolean range = k + 1 < pattern.length() && Character.isLetterOrDigit(pattern.charAt(k)) && pattern.charAt(k + 1) == '-';
                StringBuilder set = new StringBuilder();
                if (k < pattern.length()) set.append(pattern.charAt(k++));
                if (range) k++;
                for (; k < pattern.length(); k++) {
                    if (pattern.charAt(k) == ']' && (k + 1 == pattern.length() || pattern.charAt(k + 1) != ']')) break;
                    set.append(pattern.charAt(k));
                }
                i = k;
                if (range && set.length() < 2) return false; // DotNet.Glob rejects the pattern
                if (set.length() == 0 || range && set.charAt(1) < set.charAt(0)) {
                    re.append(negate ? "(?s:.)" : "(?!)");
                    continue;
                }
                re.append(negate ? "[^" : "[");
                for (int n = 0; n < (range ? 2 : set.length()); n++) re.append(n == 1 && range ? "-" : "").append("\\x{").append(Integer.toHexString(set.charAt(n))).append('}');
                re.append(']');
            }
        }
        return platform.matches(re.toString());
    }

    /**
     * The globs of preserve_files or remove_files of format 3 as lip v0.37.0 writes them back ({@link #dotNetGlob});
     * "" ones are left out, a null one or one DotNet.Glob rejects is an error.
     */
    private static List<String> globs(JsonObject v, String key) {
        List<String> out = new ArrayList<>();
        JsonArray a = bArray(v.get(key), key);
        for (int i = 0; a != null && i < a.size(); i++) {
            String s = bString(a.get(i), key + "[" + i + "]");
            if (s == null) throw new IllegalArgumentException(key + "[" + i + "] is null");
            if (!s.isEmpty()) out.add(dotNetGlob(s));
        }
        return out;
    }

    /**
     * A pattern as DotNet.Glob 3.1 (lip v0.37.0) parses it and writes it back ({@code Glob.ToString()}): the same,
     * but for bracket expressions, which are written from what it reads of them: a class starting with a letter or
     * digit followed by '-' is the range of its first two characters ("[a-zA-Z]" is "[a-z]"); any other class is a
     * list of characters, its first one taken literally, "]]" read as ']' and an unclosed one closed ("[" is "[[]",
     * "[!" is "[!!]"). A range with fewer than two characters ("[a-]") is an error, as DotNet.Glob throws on it.
     */
    static String dotNetGlob(String pattern) {
        if (pattern.isEmpty()) throw new IllegalArgumentException("empty glob");
        StringBuilder out = new StringBuilder();
        int n = pattern.length();
        for (int i = 0; i < n; ) {
            char c = pattern.charAt(i++);
            if (c != '[') {
                out.append(c);
                continue;
            }
            boolean negated = i < n && pattern.charAt(i) == '!';
            char cur = c;
            if (negated) cur = pattern.charAt(i++);
            StringBuilder set = new StringBuilder();
            boolean range = false;
            if (i < n && (Character.isLetter(pattern.charAt(i)) || Character.isDigit(pattern.charAt(i)))) {
                cur = pattern.charAt(i++);
                range = i < n && pattern.charAt(i) == '-';
            } else if (i < n) {
                cur = pattern.charAt(i++); // a failed read at the end keeps the last character read
            }
            set.append(cur);
            if (range) i++;
            while (i < n) {
                cur = pattern.charAt(i++);
                if (cur == ']' && !(i < n && pattern.charAt(i) == ']')) break;
                set.append(cur);
            }
            out.append('[').append(negated ? "!" : "");
            if (range) {
                if (set.length() < 2) throw new IllegalArgumentException("'" + pattern + "' has a range without its end");
                out.append(set.charAt(0)).append('-').append(set.charAt(1));
            } else {
                out.append(set);
            }
            out.append(']');
        }
        return out.toString();
    }

    /** The format_version of a tooth.json object, written as 1, 2 or 3 exactly (lip v0.37.0 rejects 3.0); -1 otherwise. */
    public static int formatVersion(JsonObject t) {
        JsonElement fv = t.get("format_version");
        return fv != null && fv.isJsonPrimitive() && fv.getAsJsonPrimitive().isNumber()
                && fv.getAsString().matches("[123]") ? fv.getAsInt() : -1;
    }

    /** Reads a tooth.json object as a validated format 3 one (templates rendered). */
    public static JsonObject format3(JsonObject t) {
        int format = formatVersion(t);
        if (format == 1) t = v2ToV3(v1ToV2(t));
        else if (format == 2) t = v2ToV3(t);
        else if (format == 3) t = PackageTemplates.render(t, t).getAsJsonObject();
        else throw new IllegalArgumentException("format_version is not 1, 2 or 3");
        boolean written3 = format == 3;
        if (!FORMAT_UUID.equals(Json.string(t, "format_uuid", true))) throw new IllegalArgumentException("unknown format_uuid");
        String id = Json.string(t, "tooth", true);
        String reason = SourceChecks.checkModulePath(id);
        if (reason != null) throw new IllegalArgumentException("tooth '" + id + "': " + reason);
        if (!t.has("version") || !t.get("version").isJsonNull()) looseVersion(Json.string(t, "version", true));
        JsonObject info = obj(t, "info");
        if (info != null) {
            for (String tag : list(info, "tags")) if (!TAG.matcher(tag).matches()) throw new IllegalArgumentException("tag '" + tag + "'");
        }
        if (t.has("variants") && t.get("variants").isJsonNull()) throw new IllegalArgumentException("variants is null");
        for (JsonObject v : objects(t, "variants")) {
            noNull(v, "label", "platform");
            if (!str(v, "label").isEmpty() && !SourceChecks.isVariant(str(v, "label"))) throw new IllegalArgumentException("label '" + str(v, "label") + "'");
            str(v, "platform");
            JsonObject deps = obj(v, "dependencies");
            for (String k : deps == null ? new LinkedHashSet<String>() : deps.keySet()) {
                if (PackageFileParser.isFakeDependency(k)) {
                    if (!PackageFileParser.isDefinedFakeDependency(k)) continue;
                    String fakeVal = Json.string(deps, k, true);
                    if (PackageFileParser.checkFakeDependency(k, fakeVal) != null) {
                        throw new IllegalArgumentException("dependency " + k);
                    }
                    continue;
                }
                if (PackageFileParser.checkDependencyKey(k) != null || SemVerCore.Range.parse(Json.string(deps, k, true)) == null) {
                    throw new IllegalArgumentException("dependency " + k);
                }
            }
            for (JsonObject a : objects(v, "assets")) {
                if (!Json.string(a, "type", true).matches("self|tar|tgz|uncompressed|zip")) throw new IllegalArgumentException("asset type");
                for (String u : list(a, "urls")) if (written3 && u.isEmpty()) throw new IllegalArgumentException("empty url");
                for (JsonObject p : objects(a, "placements")) {
                    String dest = Json.string(p, "dest", true);
                    Json.string(p, "src", true);
                    if (!Json.string(p, "type", true).matches("file|dir") || dest.contains("..") || dest.startsWith("/")) {
                        throw new IllegalArgumentException("placement to '" + dest + "'");
                    }
                }
            }
            globs(v, "preserve_files");
            globs(v, "remove_files");
            JsonObject s = obj(v, "scripts");
            for (String key : SCRIPTS) if (s != null) list(s, key);
        }
        return t;
    }

    /** A tooth.json version read leniently (leading 'v', missing minor or patch, leading zeros). */
    public static String looseVersion(String s) {
        Matcher m = Pattern.compile("\\s*[vV]?([0-9]+)(?:\\.([0-9]+))?(?:\\.([0-9]+))?([-+].*?)?\\s*").matcher(s);
        SemVerCore v = m.matches() ? SemVerCore.parse(num(m.group(1)) + "." + num(m.group(2)) + "." + num(m.group(3))
                + (m.group(4) == null ? "" : m.group(4))) : null;
        if (v == null) throw new IllegalArgumentException("version '" + s + "' is not a version");
        return v.toString();
    }

    private static String num(String digits) {
        return digits == null ? "0" : new java.math.BigInteger(digits).toString();
    }

    // Formats 1 and 2 are read as System.Text.Json reads them into the models of lip v0.37.0: names are
    // case-sensitive, unknown members are ignored, required members must be present (null is allowed), and a value
    // of another JSON type than its member's is an error.

    private static void require(JsonObject o, String path, String... names) {
        for (String n : names) if (!o.has(n)) throw new IllegalArgumentException(path + ": '" + n + "' is missing");
    }

    /** A string or null; null when absent. */
    private static String bString(JsonElement v, String path) {
        if (v == null || v.isJsonNull()) return null;
        if (!v.isJsonPrimitive() || !v.getAsJsonPrimitive().isString()) throw new IllegalArgumentException(path + " is not a string");
        return v.getAsString();
    }

    /** An object or null; null when absent. */
    private static JsonObject bObject(JsonElement v, String path) {
        if (v == null || v.isJsonNull()) return null;
        if (!v.isJsonObject()) throw new IllegalArgumentException(path + " is not an object");
        return v.getAsJsonObject();
    }

    /** An array or null; null when absent. */
    private static JsonArray bArray(JsonElement v, String path) {
        if (v == null || v.isJsonNull()) return null;
        if (!v.isJsonArray()) throw new IllegalArgumentException(path + " is not an array");
        return v.getAsJsonArray();
    }

    /** A list of strings or null (its members may be null); null when absent. */
    private static List<String> bStrings(JsonElement v, String path) {
        JsonArray a = bArray(v, path);
        if (a == null) return null;
        List<String> out = new ArrayList<>();
        for (int i = 0; i < a.size(); i++) out.add(bString(a.get(i), path + "[" + i + "]"));
        return out;
    }

    /** A dictionary of strings (or null) by name, or null; null when absent. */
    private static LinkedHashMap<String, String> bDict(JsonElement v, String path) {
        JsonObject o = bObject(v, path);
        if (o == null) return null;
        LinkedHashMap<String, String> out = new LinkedHashMap<>();
        for (String k : o.keySet()) out.put(k, bString(o.get(k), path + "['" + k + "']"));
        return out;
    }

    /** lip v0.37.0's format 1 to format 2 upgrade, as a format 2 object. */
    private static JsonObject v1ToV2(JsonObject m) {
        require(m, "$", "format_version", "tooth", "version");
        String tooth = bString(m.get("tooth"), "$.tooth"), version = bString(m.get("version"), "$.version");
        LinkedHashMap<String, List<List<String>>> deps = null;
        JsonObject d = bObject(m.get("dependencies"), "$.dependencies");
        if (d != null) {
            deps = new LinkedHashMap<>();
            for (String k : d.keySet()) {
                String path = "$.dependencies['" + k + "']";
                JsonArray groups = bArray(d.get(k), path);
                List<List<String>> g = null;
                if (groups != null) {
                    g = new ArrayList<>();
                    for (int i = 0; i < groups.size(); i++) g.add(bStrings(groups.get(i), path + "[" + i + "]"));
                }
                deps.put(k, g);
            }
        }
        JsonObject information = bObject(m.get("information"), "$.information");
        List<String[]> placement = null;
        JsonArray pa = bArray(m.get("placement"), "$.placement");
        if (pa != null) {
            placement = new ArrayList<>();
            for (int i = 0; i < pa.size(); i++) {
                String path = "$.placement[" + i + "]";
                JsonObject p = bObject(pa.get(i), path);
                if (p == null) {
                    placement.add(null);
                    continue;
                }
                require(p, path, "source", "destination");
                bString(p.get("GOOS"), path + ".GOOS");
                bString(p.get("GOARCH"), path + ".GOARCH");
                placement.add(new String[] {bString(p.get("source"), path + ".source"), bString(p.get("destination"), path + ".destination")});
            }
        }
        bStrings(m.get("possession"), "$.possession");
        JsonArray ca = bArray(m.get("commands"), "$.commands");
        List<JsonObject> commands = null;
        if (ca != null) {
            commands = new ArrayList<>();
            for (int i = 0; i < ca.size(); i++) {
                String path = "$.commands[" + i + "]";
                JsonObject c = bObject(ca.get(i), path);
                if (c != null) {
                    require(c, path, "type", "commands");
                    bString(c.get("type"), path + ".type");
                    bStrings(c.get("commands"), path + ".commands");
                    bString(c.get("GOOS"), path + ".GOOS");
                    bString(c.get("GOARCH"), path + ".GOARCH");
                }
                commands.add(c);
            }
        }

        JsonObject info = new JsonObject();
        for (String key : new String[] {"name", "description", "author"}) {
            JsonElement v = information == null ? null : information.get(key);
            info.addProperty(key, v == null || v.isJsonNull() ? "" : bString(v, "$.information." + key));
        }
        JsonArray tags = new JsonArray();
        JsonElement t = information == null ? null : information.get("tags");
        if (t != null && t.isJsonArray()) { // any other value of "tags" is ignored
            for (JsonElement e : t.getAsJsonArray()) {
                String s = bString(e, "$.information.tags[]");
                tags.add(s == null ? "" : s);
            }
        }
        info.add("tags", tags);

        JsonObject out = new JsonObject();
        out.addProperty("format_version", 2);
        out.addProperty("tooth", tooth);
        out.addProperty("version", version);
        out.add("info", info);
        Map<String, JsonObject> platforms = new LinkedHashMap<>();
        if (commands != null) {
            JsonObject root = new JsonObject();
            for (int i = 0; i < commands.size(); i++) {
                JsonObject c = commands.get(i);
                if (c == null) throw new IllegalArgumentException("$.commands[" + i + "] is null");
                String type = bString(c.get("type"), ""), goos = bString(c.get("GOOS"), "");
                List<String> cmds = bStrings(c.get("commands"), "");
                if (type == null || cmds == null) throw new IllegalArgumentException("$.commands[" + i + "] has a null type or commands");
                JsonObject target = root;
                if (goos != null && !goos.isEmpty()) {
                    String goarch = bString(c.get("GOARCH"), "");
                    String key = goos + "\0" + (goarch == null ? "\0" : goarch);
                    JsonObject p = platforms.get(key);
                    if (p == null) {
                        platforms.put(key, p = new JsonObject());
                        p.addProperty("goos", goos);
                        if (goarch != null) p.addProperty("goarch", goarch);
                        p.add("commands", new JsonObject());
                    }
                    target = p.getAsJsonObject("commands");
                }
                String list = type.equalsIgnoreCase("install") ? "post_install" : type.equalsIgnoreCase("uninstall") ? "pre_uninstall" : null;
                if (list == null) continue;
                JsonArray a = target.has(list) ? target.getAsJsonArray(list) : new JsonArray();
                for (String s : cmds) a.add(s == null ? JsonNull.INSTANCE : new JsonPrimitive(s));
                target.add(list, a);
            }
            if (root.size() > 0) out.add("commands", root);
        }
        if (deps != null) {
            JsonObject o = new JsonObject();
            for (Map.Entry<String, List<List<String>>> e : deps.entrySet()) {
                if (e.getValue() == null) throw new IllegalArgumentException("$.dependencies['" + e.getKey() + "'] is null");
                List<String> groups = new ArrayList<>();
                for (List<String> g : e.getValue()) {
                    if (g == null) throw new IllegalArgumentException("$.dependencies['" + e.getKey() + "'] has a null group");
                    List<String> parts = new ArrayList<>();
                    for (String s : g) parts.add(s == null ? "" : s);
                    groups.add(String.join(" && ", parts));
                }
                o.addProperty(e.getKey(), String.join(" || ", groups));
            }
            out.add("dependencies", o);
        }
        if (placement != null) {
            JsonArray place = new JsonArray();
            for (int i = 0; i < placement.size(); i++) {
                String[] p = placement.get(i);
                if (p == null || p[0] == null || p[1] == null) {
                    throw new IllegalArgumentException("$.placement[" + i + "] needs the strings source and destination");
                }
                JsonObject o = new JsonObject();
                o.addProperty("src", p[0]);
                o.addProperty("dest", p[1].replaceAll("\\*+$", ""));
                place.add(o);
            }
            JsonObject files = new JsonObject();
            files.add("place", place);
            out.add("files", files);
        }
        if (!platforms.isEmpty()) {
            JsonArray p = new JsonArray();
            for (JsonObject o : platforms.values()) p.add(o);
            out.add("platforms", p);
        }
        return out;
    }

    /** The members of format 2 that a platform and the root both have, bound. */
    private static final class V2Fields {
        String assetUrl;
        JsonObject commands; // null: none
        LinkedHashMap<String, String> dependencies; // null: none
        JsonObject files; // null: none
        List<JsonObject> place; // files.place; null: none; members may be null
        List<String> preserve, remove; // null: none

        V2Fields(JsonObject o, String path) {
            assetUrl = bString(o.get("asset_url"), path + ".asset_url");
            commands = bObject(o.get("commands"), path + ".commands");
            if (commands != null) for (String k : V2_SCRIPTS) bStrings(commands.get(k), path + ".commands." + k);
            dependencies = bDict(o.get("dependencies"), path + ".dependencies");
            bDict(o.get("prerequisites"), path + ".prerequisites");
            files = bObject(o.get("files"), path + ".files");
            if (files == null) return;
            JsonArray pa = bArray(files.get("place"), path + ".files.place");
            if (pa != null) {
                place = new ArrayList<>();
                for (int i = 0; i < pa.size(); i++) {
                    String p = path + ".files.place[" + i + "]";
                    JsonObject pl = bObject(pa.get(i), p);
                    if (pl != null) {
                        require(pl, p, "src", "dest");
                        bString(pl.get("src"), p + ".src");
                        bString(pl.get("dest"), p + ".dest");
                    }
                    place.add(pl);
                }
            }
            preserve = bStrings(files.get("preserve"), path + ".files.preserve");
            remove = bStrings(files.get("remove"), path + ".files.remove");
        }
    }

    private static final String[] V2_SCRIPTS = {"pre_install", "post_install", "pre_uninstall", "post_uninstall"};

    /** lip v0.37.0's format 2 to format 3 upgrade, as a format 3 object (templates of format 2 rendered). */
    private static JsonObject v2ToV3(JsonObject m) {
        require(m, "$", "format_version", "tooth", "version", "info");
        String tooth = bString(m.get("tooth"), "$.tooth"), version = bString(m.get("version"), "$.version");
        JsonObject info = bObject(m.get("info"), "$.info");
        List<String> tags = null;
        if (info != null) {
            require(info, "$.info", "name", "description", "author", "tags");
            for (String k : new String[] {"name", "description", "author", "avatar_url"}) bString(info.get(k), "$.info." + k);
            tags = bStrings(info.get("tags"), "$.info.tags");
        }
        V2Fields root = new V2Fields(m, "$");
        List<JsonObject> platforms = null; // members may be null
        List<V2Fields> platformFields = new ArrayList<>();
        JsonArray pa = bArray(m.get("platforms"), "$.platforms");
        if (pa != null) {
            platforms = new ArrayList<>();
            for (int i = 0; i < pa.size(); i++) {
                String path = "$.platforms[" + i + "]";
                JsonObject p = bObject(pa.get(i), path);
                if (p != null) {
                    require(p, path, "goos");
                    bString(p.get("goos"), path + ".goos");
                    bString(p.get("goarch"), path + ".goarch");
                }
                platforms.add(p);
                platformFields.add(p == null ? null : new V2Fields(p, path));
            }
        }

        if (tooth == null) throw new IllegalArgumentException("$.tooth is null");
        if (version == null) throw new IllegalArgumentException("$.version is null");
        if (info == null) throw new IllegalArgumentException("$.info is null");
        JsonObject vars = new JsonObject();
        vars.addProperty("version", version);
        vars.addProperty("path", tooth);
        JsonObject i3 = new JsonObject();
        i3.add("name", info.get("name"));
        i3.add("description", info.get("description"));
        if (tags == null) {
            i3.add("tags", JsonNull.INSTANCE);
        } else {
            if (tags.contains(null)) throw new IllegalArgumentException("$.info.tags has null");
            i3.add("tags", stringArray(tags));
        }
        i3.addProperty("avatar_url", v2Render(bString(info.get("avatar_url"), ""), vars));

        // Without platforms, the root makes one variant without a platform, whose ranges are SemVer ranges and whose
        // places, without an asset_url, are of a self asset; a platform (also one that is null) uses its own members
        // and else those of the root, with ranges of npm.
        if (platforms == null) {
            platforms = new ArrayList<>();
            platforms.add(null);
            platformFields.add(null);
        }
        JsonArray variants = new JsonArray();
        boolean pattern = false;
        for (int k = 0; k < platforms.size(); k++) {
            JsonObject p = platforms.get(k);
            V2Fields pf = platformFields.get(k);
            LinkedHashMap<String, String> depSrc = pf != null && pf.dependencies != null ? pf.dependencies : root.dependencies;
            JsonObject deps = new JsonObject();
            for (Map.Entry<String, String> e : depSrc == null ? new LinkedHashMap<String, String>().entrySet() : depSrc.entrySet()) {
                if (PackageFileParser.isFakeDependency(e.getKey())) {
                    if (PackageFileParser.isDefinedFakeDependency(e.getKey())
                            && PackageFileParser.MODPACK_RANGE.equals(e.getValue())) {
                        deps.addProperty(e.getKey(), PackageFileParser.MODPACK_RANGE);
                    }
                    continue;
                }
                String id = netPackageId(e.getKey());
                if (id == null || e.getValue() == null) continue; // lip v0.37.0 ignores invalid dependencies
                SemVerCore.Range r = p == null ? SemVerCore.Range.parse(e.getValue()) : SemVerCore.Range.parseNpm(e.getValue());
                if (r != null) deps.addProperty(id, r.toString());
            }
            List<JsonObject> places = pf != null && pf.place != null ? pf.place : root.place;
            JsonArray assets = new JsonArray();
            String assetUrl = pf != null && pf.assetUrl != null ? pf.assetUrl : root.assetUrl;
            if (assetUrl != null || p == null && places != null) {
                String url = assetUrl == null ? null : v2Render(assetUrl, vars);
                JsonObject a = new JsonObject();
                a.addProperty("type", url == null ? "self" : assetType(url));
                JsonArray urls = new JsonArray();
                if (url != null) urls.add(url);
                a.add("urls", urls);
                JsonArray placements = new JsonArray();
                for (int i = 0; places != null && i < places.size(); i++) {
                    JsonObject pl = places.get(i);
                    if (pl == null) throw new IllegalArgumentException("files.place[" + i + "] is null");
                    String src = bString(pl.get("src"), ""), dest = v2Render(bString(pl.get("dest"), ""), vars);
                    if (src == null) throw new IllegalArgumentException("files.place[" + i + "].src is null");
                    JsonObject o = new JsonObject();
                    o.addProperty("type", src.endsWith("*") ? "dir" : "file");
                    o.addProperty("src", v2Render(src, vars).replaceAll("\\*+$", ""));
                    o.addProperty("dest", dest);
                    placements.add(o);
                }
                a.add("placements", placements);
                assets.add(a);
            }
            String platform = p == null ? "" : goPlatform(p);
            pattern |= platform.contains("*");
            JsonObject cmds = pf != null && pf.commands != null ? pf.commands : root.commands;
            JsonObject scripts = new JsonObject();
            for (String key : SCRIPTS) {
                JsonArray out = new JsonArray();
                List<String> l = cmds == null || key.equals("install") || key.equals("uninstall") ? null : bStrings(cmds.get(key), "");
                for (String s : l == null ? new ArrayList<String>() : l) out.add(v2Render(s, vars));
                scripts.add(key, out);
            }
            JsonObject v = new JsonObject();
            v.addProperty("label", "");
            v.addProperty("platform", platform);
            v.add("dependencies", deps);
            v.add("assets", assets);
            v.add("preserve_files", v2Globs(pf != null && pf.preserve != null ? pf.preserve : root.preserve, vars));
            v.add("remove_files", v2Globs(pf != null && pf.remove != null ? pf.remove : root.remove, vars));
            v.add("scripts", scripts);
            variants.add(v);
        }
        if (pattern) {
            // lip v0.37.0 added an empty variant for its own platform when a platform is a pattern, so that the
            // label "" has a variant for every platform; an empty variant without a platform does the same.
            JsonObject empty = new JsonObject();
            empty.addProperty("label", "");
            empty.addProperty("platform", "");
            JsonArray all = new JsonArray();
            all.add(empty);
            all.addAll(variants);
            variants = all;
        }
        JsonObject out = new JsonObject();
        out.addProperty("format_version", 3);
        out.addProperty("format_uuid", FORMAT_UUID);
        out.addProperty("tooth", tooth);
        out.addProperty("version", version);
        out.add("info", i3);
        out.add("variants", variants);
        return out;
    }

    private static final Pattern NET_PACKAGE_ID = Pattern.compile("([^#]+)(?:#([^#]*))?");
    private static final Pattern NET_VARIANT = Pattern.compile("(?:[a-z0-9_]+(?:/[a-z0-9_]+)?)?\n?");

    /**
     * lip v0.37.0's {@code PackageId.Parse(key).ToString()}, or null when it rejects the key: a module path and an
     * optional '#' and variant, "" or "&lt;variant&gt;\n" also being a variant (the '$' of .NET's regular expressions).
     */
    static String netPackageId(String key) {
        Matcher m = NET_PACKAGE_ID.matcher(key);
        if (!m.matches()) return null;
        String path = m.group(1), variant = m.group(2) == null ? "" : m.group(2);
        if (SourceChecks.checkModulePath(path) != null || !NET_VARIANT.matcher(variant).matches()) return null;
        return variant.isEmpty() ? path : path + "#" + variant;
    }

    /** The preserve or remove globs of format 2 rendered; an empty (or null) one is an error. */
    private static JsonArray v2Globs(List<String> globs, JsonObject vars) {
        JsonArray out = new JsonArray();
        for (String s : globs == null ? new ArrayList<String>() : globs) {
            String g = v2Render(s, vars);
            if (g.isEmpty()) throw new IllegalArgumentException("empty glob");
            out.add(g);
        }
        return out;
    }

    /** A template of format 2 rendered: "$(name)" is "{{name}}"; null is "". */
    private static String v2Render(String s, JsonObject vars) {
        return s == null ? "" : PackageTemplates.render(V2_TEMPLATE.matcher(s).replaceAll("{{$1}}"), vars);
    }

    private static String assetType(String url) {
        String ext = url.substring(url.lastIndexOf('.') + 1);
        return ext.equals("tar") ? "tar" : ext.equals("tgz") || ext.equals("gz") ? "tgz" : ext.equals("zip") ? "zip" : "uncompressed";
    }

    private static String goPlatform(JsonObject p) {
        String goos = bString(p.get("goos"), ""), goarch = bString(p.get("goarch"), "");
        String os = goos == null ? null : goos.equals("windows") ? "win" : goos.equals("darwin") ? "osx" : goos.matches("linux|ios|android") ? goos : null;
        String arch = goarch == null ? "*" : goarch.equals("amd64") ? "x64" : goarch.equals("386") ? "x86"
                : goarch.matches("arm64|arm") ? goarch : goarch.equals("loong64") ? "loongarch64" : null;
        if (os == null || arch == null) throw new IllegalArgumentException("unsupported GOOS/GOARCH " + goos + "/" + goarch);
        return os + "-" + arch;
    }

    private static void stringOrNull(JsonElement e) {
        if (e != null && !e.isJsonNull() && !(e.isJsonPrimitive() && e.getAsJsonPrimitive().isString())) {
            throw new IllegalArgumentException("a value is not a string");
        }
    }

    private static void copy(JsonObject from, JsonObject to, String key) {
        String s = opt(from, key);
        if (s != null) to.addProperty(key, s);
    }

    /** Throws when one of {@code keys} is present with the value null. */
    private static void noNull(JsonObject o, String... keys) {
        for (String k : keys) if (o.has(k) && o.get(k).isJsonNull()) throw new IllegalArgumentException("'" + k + "' is null");
    }

    /** An object member, null when absent or null. */
    public static JsonObject obj(JsonObject o, String key) {
        return o.has(key) && !o.get(key).isJsonNull() ? Json.object(o, key) : null;
    }

    /** A string member, null when absent or null. */
    public static String opt(JsonObject o, String key) {
        return o.has(key) && !o.get(key).isJsonNull() && o.get(key).isJsonPrimitive() ? Json.string(o, key, false) : null;
    }

    /** A string member, "" when absent or null. */
    public static String str(JsonObject o, String key) {
        return o.has(key) && !o.get(key).isJsonNull() ? Json.string(o, key, true) : "";
    }

    /** An array of strings, empty when absent or null. */
    public static List<String> list(JsonObject o, String key) {
        List<String> l = new ArrayList<>();
        if (!o.has(key) || o.get(key).isJsonNull()) return l;
        for (JsonElement e : Json.array(o, key)) {
            stringOrNull(e);
            l.add(e.isJsonNull() ? "" : e.getAsString());
        }
        return l;
    }

    /** An array of objects, empty when absent or null. */
    public static List<JsonObject> objects(JsonObject o, String key) {
        List<JsonObject> out = new ArrayList<>();
        if (!o.has(key) || o.get(key).isJsonNull()) return out;
        for (JsonElement e : Json.array(o, key)) {
            if (!e.isJsonObject()) throw new IllegalArgumentException("a member of '" + key + "' is not an object");
            out.add(e.getAsJsonObject());
        }
        return out;
    }

    private static JsonArray stringArray(List<String> l) {
        JsonArray a = new JsonArray();
        for (String s : l) a.add(s);
        return a;
    }
}
