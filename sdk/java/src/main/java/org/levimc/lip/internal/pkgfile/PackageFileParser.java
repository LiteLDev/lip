package org.levimc.lip.internal.pkgfile;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.toml.TomlFormatException;
import org.levimc.lip.internal.toml.TomlJson;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.regex.Pattern;

/**
 * Reads package files (protocol/lip.toml.5.scd, protocol/schemas/lip.schema.toml): {@code lip.toml} as TOML with its templates
 * rendered, or the package file that a {@code tooth.json} stands for in an environment
 * (protocol/lip-compatibility.7.scd, "tooth.json"), validated. A file that is not valid is a
 * {@link PackageFormatException}.
 */
public final class PackageFileParser {
    private PackageFileParser() {
    }

    /** The name of the package file in the root of a package. */
    public static final String FILE_NAME = "lip.toml";

    /** The key of the format of a package file, and the format of those this SDK reads and writes. */
    public static final String FORMAT_KEY = "format";

    public static final int FORMAT = 4;

    public static final String SIDE_SERVER = "server";

    public static final String SIDE_CLIENT = "client";

    /** The fake dependency that marks the entry of a modpack (protocol/lip-package.7.scd, "Dependency kinds"). */
    public static final String MODPACK_KEY = "@modpack";

    /** The fake dependency that marks a prerequisite library; it has no effect on resolution. */
    public static final String LIBRARY_KEY = "@library";

    /** The only value of a defined fake dependency: {@link #MODPACK_KEY} or {@link #LIBRARY_KEY}. */
    public static final String MODPACK_RANGE = "*";

    /** The virtual dependency on the game: the canonical name, which writers write. */
    public static final String MINECRAFT = "github.com/LiteLDev/minecraft";

    /** The legacy alias of {@link #MINECRAFT}, which readers accept. */
    public static final String BDS = "github.com/LiteLDev/bds";

    /** Why an entry, or the state file, is invalid when it uses the keys of lip before v0.40 (as lip words it). */
    public static final String OLD_KEYS_REASON = "uses the keys \"platform\" and \"runtime\" of lip before v0.40;"
            + " rename \"platform\" to \"side\" and \"runtime\" to \"platform\"";

    /** A platform: a .NET runtime identifier without wildcards. */
    private static final Pattern PLATFORM = Pattern.compile("[A-Za-z0-9_]+(?:[.-][A-Za-z0-9_]+)*");

    /** The asset types whose archive is downloaded from {@code urls} or embedded by {@code src}. */
    private static final String TYPED = "mcmod|mcpack|mcaddon|mcworld";

    /** Reads a {@code lip.toml}: TOML, then its templates rendered with its top-level members, then validated. */
    public static PackageDocument parseToml(byte[] data) {
        JsonObject written;
        try {
            written = TomlJson.parse(data);
        } catch (TomlFormatException e) {
            throw new PackageFormatException("Not a package: its " + FILE_NAME + " is not valid: " + e.getMessage(), e);
        }
        JsonObject rendered;
        try {
            rendered = PackageTemplates.renderDocument(written);
        } catch (IllegalArgumentException e) {
            throw new PackageFormatException("Not a package: its " + FILE_NAME + " is not valid: " + e.getMessage(), e);
        }
        return parse(rendered, FILE_NAME);
    }

    /**
     * Reads the package file that the {@code tooth.json} {@code toothJson} stands for in the environment (side,
     * platform); {@code tagVersion} (or null) is the version of the tag of a git archive.
     */
    public static PackageDocument parseToothJson(byte[] toothJson, String side, String platform, String tagVersion) {
        JsonObject derived;
        try {
            derived = ToothCompat.derive(toothJson, side, platform, tagVersion);
        } catch (IllegalArgumentException e) {
            throw new PackageFormatException("Not a package: its " + ToothCompat.FILE_NAME + " cannot be read: "
                    + e.getMessage(), e);
        }
        return parse(derived, ToothCompat.FILE_NAME);
    }

    /** Validates the JSON value of a package file whose templates are rendered (as the state file records it). */
    public static PackageDocument parse(JsonObject json) {
        return parse(json, FILE_NAME);
    }

    /** Null when {@code data} is a valid {@code lip.toml}, else why not (as lip words it). */
    public static String check(byte[] data) {
        try {
            parseToml(data);
            return null;
        } catch (PackageFormatException e) {
            return e.getMessage();
        }
    }

    private static PackageDocument parse(JsonObject json, String packageFile) {
        try {
            return of(json, packageFile);
        } catch (PackageFormatException e) {
            throw e;
        } catch (IllegalArgumentException e) {
            throw new PackageFormatException("Not a package: the package file is not valid: " + e.getMessage(), e);
        }
    }

    /** A failure at a JSON path of a package file, worded as lip words it. */
    private static PackageFormatException invalid(String path, String reason) {
        return new PackageFormatException("Invalid package file at " + path + ": " + reason + ".");
    }

    /** Whether {@code platform} is a platform: a runtime identifier without wildcards. */
    public static boolean isPlatform(String platform) {
        return PLATFORM.matcher(platform).matches();
    }

    /** Whether an entry or a state file uses the keys of lip before v0.40: "runtime", or a side as "platform". */
    public static boolean usesOldKeys(JsonObject o) {
        JsonElement p = o.get("platform");
        return o.has("runtime") || Json.isString(p)
                && (p.getAsString().equals(SIDE_SERVER) || p.getAsString().equals(SIDE_CLIENT));
    }

    /** Whether a key of "deps" is a fake dependency: it starts with "@" and names no package. */
    public static boolean isFakeDependency(String key) {
        return key != null && key.startsWith("@");
    }

    /** Whether a fake dependency is a defined one, {@link #MODPACK_KEY} or {@link #LIBRARY_KEY}; any other is ignored. */
    public static boolean isDefinedFakeDependency(String key) {
        return MODPACK_KEY.equals(key) || LIBRARY_KEY.equals(key);
    }

    /** Null when a member of "deps" with a fake key is valid, else why not: a defined one takes only "*". */
    public static String checkFakeDependency(String key, String range) {
        if (isDefinedFakeDependency(key) && !MODPACK_RANGE.equals(range)) {
            return "the value of '" + key + "' must be \"" + MODPACK_RANGE + "\", not '" + range + "'";
        }
        return null;
    }

    /**
     * Whether a dependency key (a name without '/' expanded already) is the virtual dependency on the game: its
     * location is {@link #MINECRAFT} or {@link #BDS}, compared ASCII case-insensitively.
     */
    public static boolean isGameDependency(String key) {
        int hash = key.indexOf('#');
        String location = hash < 0 ? key : key.substring(0, hash);
        return SourceChecks.asciiEqualsIgnoreCase(location, MINECRAFT)
                || SourceChecks.asciiEqualsIgnoreCase(location, BDS);
    }

    /**
     * The game dependency as writers write it: {@link #MINECRAFT}, with the variant of the key ("", "windows" or
     * "linux", the build of the game for the server); the key itself when it is not a game dependency.
     */
    public static String canonicalGameDependency(String key) {
        if (!isGameDependency(key)) return key;
        int hash = key.indexOf('#');
        String variant = hash < 0 ? "" : key.substring(hash + 1);
        return variant.isEmpty() ? MINECRAFT : MINECRAFT + "#" + variant;
    }

    /** Null when "id" or "id#variant" (a name without '/' expanded already) is a dependency key, else why not. */
    public static String checkDependencyKey(String key) {
        if (isGameDependency(key)) {
            int at = key.indexOf('#');
            String variant = at < 0 ? "" : key.substring(at + 1);
            return variant.isEmpty() || variant.equals("windows") || variant.equals("linux") ? null
                    : "the game takes only the variants \"windows\" and \"linux\", not '" + variant + "'";
        }
        int hash = key.indexOf('#');
        if (hash >= 0 && !SourceChecks.isVariant(key.substring(hash + 1))) {
            return "'" + key.substring(hash + 1) + "' is not a variant";
        }
        return SourceChecks.checkModulePath(hash < 0 ? key : key.substring(0, hash));
    }

    /**
     * Null when {@code src} is a valid {@code src} of an embedded asset: a path of the file form of "Places"
     * (protocol/lip.toml.5.scd), with none of '*', '?' and '[', not empty and not ending with '/'; else why not.
     */
    public static String checkSrc(String src) {
        if (src.isEmpty()) return "it is empty";
        if (src.endsWith("/")) return "it ends with '/'";
        if (Glob.hasMeta(src) || src.indexOf('[') >= 0) return "it contains '*', '?' or '['";
        return isPath(src) ? null : "it is not a valid path";
    }

    /**
     * Whether {@code path} is a path of "Places" (protocol/lip.toml.5.scd): it does not start with '/' or with an ASCII
     * letter and ':', and contains no "//", no '\\' and no ".." segment.
     */
    public static boolean isPath(String path) {
        boolean drive = path.length() >= 2 && path.charAt(1) == ':'
                && (path.charAt(0) >= 'A' && path.charAt(0) <= 'Z' || path.charAt(0) >= 'a' && path.charAt(0) <= 'z');
        return !path.startsWith("/") && !drive && !path.contains("//") && path.indexOf('\\') < 0
                && !("/" + path + "/").contains("/../");
    }

    /** Null when (src, dest) is a valid member of place (protocol/lip.toml.5.scd, "Places"), else why not. */
    public static String checkPlace(String src, String dest) {
        for (String path : new String[] {src, dest}) {
            if (!isPath(path)) return "'" + path + "' is not a valid path";
        }
        boolean dirDest = dest.isEmpty() || dest.endsWith("/");
        if (Glob.hasMeta(src)) {
            return Glob.check(src) != null ? "'" + src + "' is not a valid glob" : dirDest ? null : "dest must end with '/'";
        }
        if (src.isEmpty() || src.endsWith("/")) return dirDest ? null : "dest must end with '/'";
        // The file form: dest names a file.
        return dirDest ? "dest must name a file, not be empty or end with '/'" : null;
    }

    private static PackageDocument of(JsonObject json, String packageFile) {
        if (!Json.isNumber(json.get(FORMAT_KEY), FORMAT)) {
            throw new IllegalArgumentException("'" + FORMAT_KEY + "' is not " + FORMAT);
        }
        String id = Json.string(json, "id", true), version = Json.string(json, "version", true);
        String reason = SourceChecks.checkModulePath(id);
        if (reason != null) throw new IllegalArgumentException("id '" + id + "' is not a module path: " + reason);
        if (SemVerCore.parse(version) == null) throw new IllegalArgumentException("version '" + version + "' is not a version");
        String name = null, description = null, logo = null;
        List<String> tags = new ArrayList<>();
        JsonObject info = Json.object(json, "info");
        if (info != null) {
            name = Json.string(info, "name", false);
            description = Json.string(info, "description", false);
            List<String> t = Json.strings(info, "tags");
            if (t != null) tags.addAll(t);
            logo = Json.string(info, "logo", false);
            if (logo != null && !logo.startsWith("https://")) throw new IllegalArgumentException("info.logo is not an https URL");
        }
        JsonObject variants = Json.object(json, "variants");
        if (variants == null) throw new IllegalArgumentException("'variants' is missing");
        Map<String, List<PackageDocument.Entry>> out = new LinkedHashMap<>();
        for (Map.Entry<String, JsonElement> v : variants.entrySet()) {
            String variant = v.getKey();
            if (!variant.isEmpty() && !SourceChecks.isVariant(variant)) {
                throw new IllegalArgumentException("'" + variant + "' is not a variant");
            }
            if (!v.getValue().isJsonArray() || v.getValue().getAsJsonArray().size() == 0) {
                throw new IllegalArgumentException("variants['" + variant + "'] is not a non-empty array");
            }
            List<PackageDocument.Entry> entries = new ArrayList<>();
            List<String> environments = new ArrayList<>();
            String path = "$.variants[\"" + variant + "\"]";
            for (JsonElement e : v.getValue().getAsJsonArray()) {
                if (!e.isJsonObject()) throw new IllegalArgumentException("an entry of '" + variant + "' is not an object");
                PackageDocument.Entry entry = entry(e.getAsJsonObject(), path + "[" + entries.size() + "]");
                int same = environments.indexOf(entry.side + "\n" + entry.platform);
                if (same >= 0) {
                    throw invalid(path + "[" + entries.size() + "]", "has the side and the platform of " + path + "[" + same + "]");
                }
                environments.add(entry.side + "\n" + entry.platform);
                entries.add(entry);
            }
            out.put(variant, entries);
        }
        return new PackageDocument(json, packageFile, id, version, name, description, logo, tags, out);
    }

    private static PackageDocument.Entry entry(JsonObject o, String path) {
        if (usesOldKeys(o)) throw invalid(path, OLD_KEYS_REASON);
        String side = Json.string(o, "side", true), platform = Json.string(o, "platform", true);
        if (!side.equals(SIDE_SERVER) && !side.equals(SIDE_CLIENT)) throw invalid(path + ".side", "must be \"server\" or \"client\"");
        if (!isPlatform(platform)) throw invalid(path + ".platform", "'" + platform + "' is not a runtime identifier");
        Map<String, String> deps = new LinkedHashMap<>();
        boolean modpack = false, library = false;
        JsonObject d = Json.object(o, "deps");
        if (d != null) {
            for (String written : d.keySet()) {
                if (isFakeDependency(written)) {
                    // A fake dependency that is not defined is ignored, whatever its value
                    // (protocol/lip-package.7.scd, "Dependency kinds"; protocol/schemas/lip.schema.toml).
                    if (!isDefinedFakeDependency(written)) continue;
                    String range = Json.string(d, written, true);
                    String problem = checkFakeDependency(written, range);
                    if (problem != null) throw new IllegalArgumentException("dependency '" + written + "': " + problem);
                    modpack |= written.equals(MODPACK_KEY);
                    library |= written.equals(LIBRARY_KEY);
                    continue;
                }
                String range = Json.string(d, written, true);
                String key = SourceChecks.expandShort(written);
                String reason = checkDependencyKey(key);
                if (reason != null) throw new IllegalArgumentException("dependency '" + key + "': " + reason);
                if (SemVerCore.Range.parse(range) == null) throw new IllegalArgumentException("'" + range + "' is not a range");
                deps.put(key, range);
            }
        }
        List<PackageDocument.Asset> assets = new ArrayList<>();
        JsonArray a = Json.array(o, "assets");
        int mcmods = 0;
        for (int i = 0; a != null && i < a.size(); i++) {
            if (!a.get(i).isJsonObject()) throw new IllegalArgumentException("an asset is not an object");
            PackageDocument.Asset asset = asset(a.get(i).getAsJsonObject());
            if (asset.type.equals("mcmod")) mcmods++;
            assets.add(asset);
        }
        // A modpack embeds a mod per mcmod asset; any other entry is one mod.
        if (mcmods > 1 && !modpack) throw new IllegalArgumentException("an entry has more than one mcmod asset");
        List<String> preserve = globs(o, "preserve"), purge = globs(o, "purge");
        List<String> preInstall = new ArrayList<>(), postInstall = new ArrayList<>();
        List<String> preUninstall = new ArrayList<>(), postUninstall = new ArrayList<>();
        JsonObject hooks = Json.object(o, "hooks");
        if (hooks != null) {
            addAll(preInstall, Json.strings(hooks, "pre_install"));
            addAll(postInstall, Json.strings(hooks, "post_install"));
            addAll(preUninstall, Json.strings(hooks, "pre_uninstall"));
            addAll(postUninstall, Json.strings(hooks, "post_uninstall"));
        }
        return new PackageDocument.Entry(side, platform, deps, modpack, library, assets, preserve, purge, preInstall, postInstall,
                preUninstall, postUninstall);
    }

    private static PackageDocument.Asset asset(JsonObject a) {
        String type = Json.string(a, "type", true);
        if (!type.matches("self|zip|" + TYPED)) throw new IllegalArgumentException("asset type '" + type + "'");
        List<String> urls = new ArrayList<>();
        String src = null;
        if (type.matches(TYPED)) {
            List<String> u = Json.strings(a, "urls");
            String s = Json.string(a, "src", false);
            if ((u != null) == (s != null)) {
                throw new IllegalArgumentException("a " + type + " asset must have exactly one of urls and src");
            }
            if (u != null && u.isEmpty()) throw new IllegalArgumentException("a " + type + " asset has no urls");
            if (s != null) {
                String reason = checkSrc(s);
                if (reason != null) throw new IllegalArgumentException("the src '" + s + "' of a " + type + " asset: " + reason);
                src = s;
            } else {
                urls.addAll(u);
            }
        } else if (type.equals("zip")) {
            List<String> u = Json.strings(a, "urls");
            if (u == null || u.isEmpty()) throw new IllegalArgumentException("a zip asset has no urls");
            urls.addAll(u);
        }
        List<PackageDocument.Place> places = new ArrayList<>();
        JsonArray place = Json.array(a, "place");
        if (place != null && type.matches(TYPED)) throw new IllegalArgumentException("an " + type + " asset has place");
        for (int k = 0; place != null && k < place.size(); k++) {
            if (!place.get(k).isJsonObject()) throw new IllegalArgumentException("a member of place is not an object");
            JsonObject p = place.get(k).getAsJsonObject();
            String s = Json.string(p, "src", true), dest = Json.string(p, "dest", true);
            String reason = checkPlace(s, dest);
            if (reason != null) throw new IllegalArgumentException("place " + s + " -> " + dest + ": " + reason);
            places.add(new PackageDocument.Place(s, dest));
        }
        return new PackageDocument.Asset(type, urls, src, places);
    }

    private static List<String> globs(JsonObject o, String key) {
        List<String> globs = Json.strings(o, key);
        if (globs == null) return new ArrayList<>();
        for (String g : globs) {
            String reason = Glob.check(g);
            if (reason != null) throw new IllegalArgumentException(key + " glob '" + g + "': " + reason);
        }
        return globs;
    }

    private static void addAll(List<String> to, List<String> from) {
        if (from != null) to.addAll(from);
    }
}
