package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.internal.SemVerCore;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.HashSet;
import java.util.IdentityHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

/**
 * Converts a tooth.json of format 1–3 (already read as format 3, {@link ToothCompat#format3}) into a package file (lip
 * pkg migrate, protocol/lip-compatibility.7.scd, "lip pkg migrate"), agreeing with how protocol/lip-compatibility.7.scd,
 * "tooth.json" reads it for every environment it has an entry for. The notes list what is dropped or converted with
 * another meaning, each naming the field of format 3 it comes from. Missing values, and dependency ranges that are not
 * ranges of a package file, are asked for.
 * <ul>
 * <li>The platform of a tooth.json variant is a RID pattern, while that of an entry of a package file is a RID: the
 * RIDs a platform pattern stands for, those a platform that is not a runtime identifier stands for, and those the
 * variants without a platform apply to, are asked for.</li>
 * <li>Each label becomes a variant, with an entry for each RID holding the variants of the label merged for the RID
 * ({@link ToothCompat#entry}); a RID whose merged variants have an asset of type tar, tgz or uncompressed has no
 * entry.</li>
 * <li>The side of an entry follows its dependency on github.com/LiteLDev/LeviLamina: the client for its variant
 * "client" (or "client_y"), the server for any other variant, and both, as two entries, without such a
 * dependency.</li>
 * <li>Then the client variants take the form LeviLamina has had since its first package file
 * ({@link #moveToLeviLaminaPackageFile}).</li>
 * </ul>
 */
final class ToothMigrator {
    private ToothMigrator() {
    }

    static final class Result {
        final JsonObject document;
        final List<String> notes;

        Result(JsonObject document, List<String> notes) {
            this.document = document;
            this.notes = notes;
        }
    }

    private static final String LEVILAMINA = "github.com/LiteLDev/LeviLamina";

    /**
     * The first version of LeviLamina with a package file. It has no variant "client": its variant "" has an entry
     * for each side.
     */
    private static final String FIRST_LEVILAMINA_PACKAGE_FILE = "26.60.8";

    private static final List<String> KNOWN_SCRIPTS = Arrays.asList(
            "pre_install", "install", "post_install", "pre_uninstall", "uninstall", "post_uninstall");

    static Result migrate(JsonObject tooth, Asker asker) throws PackageFileException {
        List<String> notes = new ArrayList<>();
        JsonObject document = new JsonObject();
        document.addProperty(PackageFileParser.FORMAT_KEY, PackageFileParser.FORMAT);
        document.addProperty("id", Json.string(tooth, "tooth", true));
        JsonElement version = tooth.get("version");
        document.addProperty("version", version == null || version.isJsonNull()
                ? ask(asker, "the version of the package (a SemVer version, e.g. 1.0.0), which tooth.json does not"
                        + " give", a -> SemVerCore.parse(a) != null ? null : "'" + a + "' is not a SemVer version.")
                : ToothCompat.looseVersion(Json.string(tooth, "version", true)));
        JsonObject info = ToothCompat.obj(tooth, "info");
        if (info != null) {
            document.add("info", ToothCompat.info(info));
            String avatar = ToothCompat.opt(info, "avatar_url");
            if (avatar != null && !avatar.isEmpty() && !avatar.startsWith("https://")) {
                notes.add("info.avatar_url: '" + avatar + "' does not start with \"https://\", which info.logo of"
                        + " lip.toml must; it was dropped. Set info.logo to the https URL of the logo image.");
            }
        }
        document.add("variants", variants(tooth, asker, notes));
        return new Result(document, notes);
    }

    private static JsonObject variants(JsonObject tooth, Asker asker, List<String> notes) throws PackageFileException {
        List<JsonObject> all = ToothCompat.objects(tooth, "variants");

        // The RIDs every platform pattern stands for, asked once per pattern.
        Map<String, List<String>> patterns = new HashMap<>();
        for (JsonObject v : all) {
            String platform = ToothCompat.str(v, "platform");
            if (isPattern(platform) && !patterns.containsKey(platform)) {
                patterns.put(platform, askRids(asker, "the platforms (RIDs, comma-separated) the platform pattern '"
                        + platform + "' stands for", platform));
            }
        }

        // The RIDs every platform that is neither a pattern nor a runtime identifier stands for; its variants become
        // one variant for each of them.
        Map<String, List<String>> literals = new HashMap<>();
        for (JsonObject v : all) {
            String platform = ToothCompat.str(v, "platform");
            if (!platform.isEmpty() && !isPattern(platform) && !PackageFileParser.isPlatform(platform)
                    && !literals.containsKey(platform)) {
                literals.put(platform, askRids(asker, "the platforms (RIDs, comma-separated, e.g. win-x64) the"
                        + " platform '" + platform + "', which is not a runtime identifier, stands for", null));
            }
        }
        if (!literals.isEmpty()) {
            List<JsonObject> expanded = new ArrayList<>();
            for (JsonObject v : all) {
                List<String> rids = literals.get(ToothCompat.str(v, "platform"));
                if (rids == null) {
                    expanded.add(v);
                    continue;
                }
                for (String rid : rids) {
                    JsonObject copy = v.deepCopy();
                    copy.addProperty("platform", rid);
                    expanded.add(copy);
                }
            }
            all = expanded;
        }

        boolean anyWithoutPlatform = false;
        for (JsonObject v : all) anyWithoutPlatform |= ToothCompat.str(v, "platform").isEmpty();
        List<String> anyRid = anyWithoutPlatform ? askRids(asker, "the platforms (RIDs, comma-separated, e.g."
                + " win-x64) the variants without a platform apply to", null) : new ArrayList<String>();

        Map<String, String> ranges = new HashMap<>();
        JsonObject variants = new JsonObject();
        LinkedHashSet<String> labels = new LinkedHashSet<>();
        for (JsonObject v : all) labels.add(ToothCompat.str(v, "label"));
        for (String label : labels) {
            List<JsonObject> labeled = new ArrayList<>();
            LinkedHashSet<String> rids = new LinkedHashSet<>();
            for (JsonObject v : all) {
                if (!ToothCompat.str(v, "label").equals(label)) continue;
                labeled.add(v);
                String platform = ToothCompat.str(v, "platform");
                rids.addAll(platform.isEmpty() ? anyRid
                        : isPattern(platform) ? patterns.get(platform) : Arrays.asList(platform));
            }
            for (String rid : rids) {
                List<JsonObject> merged = new ArrayList<>();
                for (JsonObject v : labeled) {
                    String platform = ToothCompat.str(v, "platform");
                    if (platform.isEmpty() || ToothCompat.platformMatches(platform, rid)) merged.add(v);
                }
                String field = "variants (label '" + label + "', " + rid + ")";
                JsonObject content = content(merged, label, rid, field, asker, notes, ranges);
                if (content == null) continue;
                for (String side : sidesOf(content)) {
                    JsonObject entry = new JsonObject();
                    entry.addProperty("side", side);
                    entry.addProperty("platform", rid);
                    for (Map.Entry<String, JsonElement> m : content.entrySet()) {
                        entry.add(m.getKey(), m.getValue().deepCopy());
                    }
                    JsonArray entries = variants.has(label) ? variants.getAsJsonArray(label) : new JsonArray();
                    entries.add(entry);
                    variants.add(label, entries);
                }
            }
        }
        moveToLeviLaminaPackageFile(variants, notes);
        return variants;
    }

    /**
     * The content of an entry for the variants of a label merged for a RID, without side and platform, with each
     * dependency range that is not a range of a package file asked for; null when the variants have no entry for the
     * RID.
     */
    private static JsonObject content(List<JsonObject> merged, String label, String rid, String field, Asker asker,
                                      List<String> notes, Map<String, String> ranges) throws PackageFileException {
        JsonObject content;
        try {
            content = ToothCompat.entry(merged, PackageFileParser.SIDE_SERVER, rid, notes, field);
        } catch (ToothCompat.MergeConflict e) {
            throw new PackageFileException("Cannot migrate tooth.json: the variants labeled '" + label + "' cannot be"
                    + " merged for " + rid + ", because " + e.reason() + "; lip v0.37.0 could not install them for "
                    + rid + " either. Fix these variants in tooth.json so that each dependency is declared, and each"
                    + " kind of script is set, in only one of the variants that apply to " + rid + ", then run 'lip"
                    + " pkg migrate' again.", e, true);
        }
        if (content == null) return null;
        content.remove("side");
        content.remove("platform");

        JsonObject deps = content.getAsJsonObject("deps");
        if (deps != null) {
            for (String key : new ArrayList<>(deps.keySet())) {
                if (PackageFileParser.isFakeDependency(key)) continue;
                String text = deps.get(key).getAsString();
                if (SemVerCore.Range.parse(text) != null) continue;
                String answer = ranges.get(key + "\n" + text);
                if (answer == null) {
                    answer = ask(asker, "a version range of lip.toml for " + field + ".dependencies[\"" + key
                            + "\"], whose range '" + text + "' is not one",
                            a -> SemVerCore.Range.parse(a) != null ? null : "'" + a + "' is not a version range.");
                    ranges.put(key + "\n" + text, answer);
                }
                deps.addProperty(key, answer);
            }
            content.add("deps", gameDependencies(deps, field, notes));
        }

        for (JsonObject v : merged) {
            for (String pattern : ToothCompat.list(v, "preserve_files")) {
                if (!pattern.isEmpty() && !pattern.replace('\\', '/').contains("/")) {
                    notes.add(field + ".preserve_files: '" + pattern + "' has no '/', so tooth.json also matched it"
                            + " against file names in every directory; it became '**/" + pattern + "'.");
                }
            }
        }
        return content;
    }

    /**
     * The dependencies with the game dependency written as writers write it (protocol/lip-package.7.scd, "Dependency
     * kinds"): github.com/LiteLDev/bds[#v], the legacy alias, becomes github.com/LiteLDev/minecraft[#v], in its place.
     * One the entry also has under the canonical name is kept as it is.
     */
    private static JsonObject gameDependencies(JsonObject deps, String field, List<String> notes) {
        JsonObject out = new JsonObject();
        for (Map.Entry<String, JsonElement> d : deps.entrySet()) {
            String key = d.getKey();
            String canonical = PackageFileParser.canonicalGameDependency(key);
            boolean taken = false;
            for (String other : deps.keySet()) taken |= !other.equals(key) && asciiEqualsIgnoreCase(other, canonical);
            if (canonical.equals(key) || taken) {
                out.add(key, d.getValue());
                continue;
            }
            out.add(canonical, d.getValue());
            String note = field.replaceFirst(", [^)]*\\)$", ")") + ".dependencies[\"" + key + "\"]: became \""
                    + canonical + "\", the name of the game that lip.toml is written with; \"" + key
                    + "\" is its legacy alias.";
            if (!notes.contains(note)) notes.add(note);
        }
        return out;
    }

    /**
     * The sides of the entries for merged variants: the client when they depend on a client variant of LeviLamina
     * ("client", or "client_" followed by a name), the server when they depend on another variant of it, and both
     * when they do not depend on it.
     */
    private static List<String> sidesOf(JsonObject content) {
        JsonObject deps = content.getAsJsonObject("deps");
        boolean any = false, client = false;
        if (deps != null) {
            for (String key : deps.keySet()) {
                int hash = key.indexOf('#');
                if (!asciiEqualsIgnoreCase(hash < 0 ? key : key.substring(0, hash), LEVILAMINA)) continue;
                any = true;
                client |= hash >= 0 && ToothCompat.isClientBuildLabel(key.substring(hash + 1));
            }
        }
        return !any ? Arrays.asList(PackageFileParser.SIDE_SERVER, PackageFileParser.SIDE_CLIENT)
                : client ? Arrays.asList(PackageFileParser.SIDE_CLIENT) : Arrays.asList(PackageFileParser.SIDE_SERVER);
    }

    /**
     * For a client variant of the tooth.json era ("client", or "client_" followed by y), the variant of a package
     * file that holds its client entries ("", or y); null for any other variant.
     */
    private static String serverVariantOf(String variant) {
        if (!ToothCompat.isClientBuildLabel(variant)) return null;
        return variant.equals("client") ? "" : variant.substring("client_".length());
    }

    /**
     * Moves the migrated variants from the client variants of the tooth.json era to the form LeviLamina has had since
     * its first package file, which has no variant "client" and whose variant "" has an entry for each side
     * (protocol/lip-compatibility.7.scd, "lip pkg migrate"). Dependencies on client variants of other packages are kept,
     * with a note.
     */
    private static void moveToLeviLaminaPackageFile(JsonObject variants, List<String> notes) {
        Map<JsonObject, String> moved = new IdentityHashMap<>();
        Set<String> noted = new HashSet<>();
        for (Map.Entry<String, JsonElement> v : variants.entrySet()) {
            String label = v.getKey();
            for (JsonElement e : v.getValue().getAsJsonArray()) {
                JsonObject entry = e.getAsJsonObject();
                JsonObject deps = entry.getAsJsonObject("deps");
                if (deps == null) continue;
                String field = "variants." + (label.isEmpty() ? "\"\"" : label) + " ("
                        + entry.get("side").getAsString() + ", " + entry.get("platform").getAsString() + ").deps";
                for (String key : new ArrayList<>(deps.keySet())) {
                    int hash = key.lastIndexOf('#');
                    String path = hash < 0 ? key : key.substring(0, hash);
                    String variant = hash < 0 ? "" : key.substring(hash + 1);
                    String target = serverVariantOf(variant);
                    if (target == null) continue;
                    if (!asciiEqualsIgnoreCase(path, LEVILAMINA)) {
                        if (noted.add(label + "\n" + key)) {
                            notes.add(field + "[\"" + key + "\"]: was kept. If " + path + " has moved to lip.toml"
                                    + " without the variant \"" + variant + "\", depend on the variant of it that has"
                                    + " a client entry instead.");
                        }
                        continue;
                    }
                    String text = deps.get(key).getAsString();
                    String raised = raiseToPackageFile(text);
                    if (raised == null) continue;
                    String newKey = target.isEmpty() ? path : path + "#" + target;
                    boolean also = false;
                    for (String other : deps.keySet()) also |= asciiEqualsIgnoreCase(other, newKey);
                    if (also) {
                        notes.add(field + "[\"" + key + "\"]: was kept, as the entry also depends on " + newKey + ".");
                        continue;
                    }
                    deps.remove(key);
                    deps.addProperty(newKey, raised);
                    moved.put(entry, target);
                    notes.add(field + "[\"" + key + "\"]: became \"" + newKey + "\" = \"" + raised + "\". Since "
                            + FIRST_LEVILAMINA_PACKAGE_FILE + ", LeviLamina has no variant \"" + variant + "\"; its"
                            + " variant \"" + target + "\" has the client build."
                            + (raised.equals(text) ? "" : " The range '" + text + "' was raised to '" + raised
                            + "', as on a client the variant \"" + target + "\" of earlier versions is the server"
                            + " build; this entry no longer installs with those."));
                }
            }
        }

        for (String label : new ArrayList<>(variants.keySet())) {
            String target = serverVariantOf(label);
            if (target == null) continue;
            JsonArray from = variants.getAsJsonArray(label);
            List<JsonObject> movable = new ArrayList<>();
            for (JsonElement e : from) {
                JsonObject entry = e.getAsJsonObject();
                if (target.equals(moved.get(entry))
                        && entry.get("side").getAsString().equals(PackageFileParser.SIDE_CLIENT)) {
                    movable.add(entry);
                }
            }
            if (movable.isEmpty()) continue;
            String targetName = "\"" + target + "\"";
            JsonArray to = variants.has(target) ? variants.getAsJsonArray(target) : new JsonArray();
            variants.add(target, to);
            for (JsonObject entry : movable) {
                String platform = entry.get("platform").getAsString();
                boolean taken = false;
                for (JsonElement e : to) {
                    JsonObject o = e.getAsJsonObject();
                    taken |= o.get("side").getAsString().equals(PackageFileParser.SIDE_CLIENT)
                            && o.get("platform").getAsString().equals(platform);
                }
                if (taken) {
                    notes.add("variants." + label + " (client, " + platform + "): was kept, as the variant "
                            + targetName + " already has an entry for the client and " + platform + ". Since "
                            + FIRST_LEVILAMINA_PACKAGE_FILE + ", a client installs the variant " + targetName
                            + " of LeviLamina, not \"" + label + "\".");
                    continue;
                }
                from.remove(entry);
                to.add(entry);
                notes.add("variants." + label + " (client, " + platform + "): became an entry of the variant "
                        + targetName + ", as LeviLamina has the client build in its variant " + targetName
                        + " since " + FIRST_LEVILAMINA_PACKAGE_FILE + ".");
            }
            if (to.size() == 0) variants.remove(target);
            if (from.size() == 0) variants.remove(label);
        }
    }

    /**
     * The range of the versions of a range from the first one of LeviLamina with a package file on, written as lip
     * writes ranges, or the range as written when it admits no earlier version; null when it admits no version from
     * that one on.
     */
    static String raiseToPackageFile(String text) {
        SemVerCore.Range range = SemVerCore.Range.parse(text);
        if (range == null) return null;
        String empty = SemVerCore.Range.parse("<0.0.0-0").toString();
        String bound = " >=" + FIRST_LEVILAMINA_PACKAGE_FILE;
        List<String> raised = new ArrayList<>();
        boolean changed = false;
        for (String part : range.toString().split(" \\|\\| ")) {
            if (part.isEmpty()) continue;
            SemVerCore.Range alone = SemVerCore.Range.parse(part);
            SemVerCore.Range from = SemVerCore.Range.parse(part.equals("*") ? bound.trim() : part + bound);
            if (alone == null || from == null) return null;
            String written = from.toString();
            if (written.equals(alone.toString())) {
                raised.add(part);
                continue;
            }
            changed = true;
            if (!written.equals(empty) && !written.isEmpty()) raised.add(written);
        }
        if (raised.isEmpty()) return null;
        return changed ? SemVerCore.Range.parse(String.join(" || ", raised)).toString() : text;
    }

    /** Asks for a non-empty list of RIDs, each matching pattern when it is given. */
    private static List<String> askRids(Asker asker, String question, String pattern) throws PackageFileException {
        String answer = ask(asker, question, a -> {
            List<String> rids = splitList(a);
            if (rids.isEmpty()) return "enter at least one RID, e.g. win-x64.";
            for (String r : rids) {
                if (!PackageFileParser.isPlatform(r)) return "'" + r + "' is not a runtime identifier.";
            }
            if (pattern != null) {
                for (String r : rids) {
                    if (!ToothCompat.platformMatches(pattern, r)) return "'" + r + "' does not match '" + pattern + "'.";
                }
            }
            return null;
        });
        return splitList(answer);
    }

    private static String ask(Asker asker, String question, java.util.function.Function<String, String> validate)
            throws PackageFileException {
        String answer = asker.askValid(question, validate);
        if (answer == null) {
            throw new PackageFileException("lip needs " + question + ", but cannot ask for it here; nothing was"
                    + " changed. Run 'lip pkg migrate' in a terminal.");
        }
        return answer.trim();
    }

    private static List<String> splitList(String text) {
        LinkedHashSet<String> out = new LinkedHashSet<>();
        for (String s : text.split(",")) {
            s = s.trim();
            if (!s.isEmpty()) out.add(s);
        }
        return new ArrayList<>(out);
    }

    /** Whether a tooth.json platform or path is a pattern. */
    private static boolean isPattern(String s) {
        return s.indexOf('*') >= 0 || s.indexOf('?') >= 0 || s.indexOf('[') >= 0;
    }

    private static boolean asciiEqualsIgnoreCase(String a, String b) {
        if (a.length() != b.length()) return false;
        for (int i = 0; i < a.length(); i++) {
            char x = a.charAt(i), y = b.charAt(i);
            if (x >= 'A' && x <= 'Z') x += 'a' - 'A';
            if (y >= 'A' && y <= 'Z') y += 'a' - 'A';
            if (x != y) return false;
        }
        return true;
    }

    /**
     * Notes for the fields of a raw tooth.json that its format 3 form does not keep and that therefore cannot reach
     * the migrated lip.toml: dependencies of format 1 and 2 whose range the migration to format 3 could not read,
     * prerequisites of format 2, and scripts of format 3 other than the six install and uninstall hooks.
     */
    static List<String> droppedFields(JsonObject root, JsonObject tooth) {
        List<String> notes = new ArrayList<>();
        int format = ToothCompat.formatVersion(root);
        if (format == 1 || format == 2) {
            Set<String> kept = new HashSet<>();
            for (JsonObject v : ToothCompat.objects(tooth, "variants")) {
                JsonObject deps = ToothCompat.obj(v, "dependencies");
                if (deps != null) kept.addAll(deps.keySet());
            }
            // As in the migration to format 3: a platform of format 2 with its own dependencies uses them instead of
            // the root ones.
            JsonObject rootDependencies = objectOrNull(root.get("dependencies"));
            List<JsonObject> effective = new ArrayList<>();
            JsonElement platforms = root.get("platforms");
            if (platforms != null && platforms.isJsonArray() && platforms.getAsJsonArray().size() > 0) {
                for (JsonElement p : platforms.getAsJsonArray()) {
                    JsonObject own = p.isJsonObject() ? objectOrNull(p.getAsJsonObject().get("dependencies")) : null;
                    effective.add(own != null ? own : rootDependencies);
                }
            } else {
                effective.add(rootDependencies);
            }
            LinkedHashSet<String> dependencies = new LinkedHashSet<>();
            for (JsonObject d : effective) if (d != null) dependencies.addAll(d.keySet());
            for (String dependency : dependencies) {
                if (kept.contains(dependency)) continue;
                notes.add("dependencies[\"" + dependency + "\"]: its range cannot be read in tooth.json format 3, so it"
                        + " was dropped (lip installs this tooth.json without it, too); add it to dependencies by"
                        + " hand.");
            }
            JsonObject prerequisites = objectOrNull(root.get("prerequisites"));
            if (prerequisites != null && prerequisites.size() > 0) {
                notes.add("prerequisites: has no equivalent in lip.toml and was dropped; declare the packages that"
                        + " must already be installed as dependencies instead.");
            }
        } else if (format == 3) {
            JsonElement variants = root.get("variants");
            if (variants == null || !variants.isJsonArray()) return notes;
            int i = 0;
            for (JsonElement variant : variants.getAsJsonArray()) {
                JsonObject scripts = variant.isJsonObject() ? objectOrNull(variant.getAsJsonObject().get("scripts")) : null;
                if (scripts != null) {
                    for (Map.Entry<String, JsonElement> script : scripts.entrySet()) {
                        boolean empty = script.getValue().isJsonArray() && script.getValue().getAsJsonArray().size() == 0;
                        if (!KNOWN_SCRIPTS.contains(script.getKey()) && !empty) {
                            notes.add("variants[" + i + "].scripts." + script.getKey() + ": lip.toml only has install"
                                    + " and uninstall hooks; it was dropped.");
                        }
                    }
                }
                i++;
            }
        }
        return notes;
    }

    private static JsonObject objectOrNull(JsonElement e) {
        return e != null && e.isJsonObject() ? e.getAsJsonObject() : null;
    }
}
