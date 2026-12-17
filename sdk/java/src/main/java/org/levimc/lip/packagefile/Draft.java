package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.LipException;
import org.levimc.lip.internal.toml.TomlJson;
import org.levimc.lip.internal.toml.TomlPatcher;

import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.CodingErrorAction;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.EnumMap;
import java.util.List;
import java.util.Map;

/**
 * The editor of a package file (prot/lip-tui.1.scd, "Package file"): the values of a {@code lip.toml} as written,
 * each template as written, changed by {@link #set}, checked by {@link #check} and written by {@link #save} with the
 * rest of the text kept as it is.
 *
 * <p>A key is a dotted TOML key (prot/lip.toml.5.scd, "Keys") in which a segment that is a decimal integer is the
 * index of an element of an array, such as {@code variants."".0.deps."github.com/a/b"}; an index equal to the length
 * of the array appends to it.
 */
public final class Draft {
    private static final String KEY_SENTINEL_VALUE = "lip draft key";
    private static final String KEY_SENTINEL = "\"" + KEY_SENTINEL_VALUE + "\"";

    private static final byte[] BOM = {(byte) 0xEF, (byte) 0xBB, (byte) 0xBF};

    private static final Map<DraftProblemKind, String> MESSAGES = new EnumMap<>(DraftProblemKind.class);

    static {
        MESSAGES.put(DraftProblemKind.REQUIRED, "A value is required.");
        MESSAGES.put(DraftProblemKind.NOT_MODULE_PATH, "This is not a package id.");
        MESSAGES.put(DraftProblemKind.NOT_VERSION, "This is not a SemVer version.");
        MESSAGES.put(DraftProblemKind.LEADING_V, "A version does not start with \"v\".");
        MESSAGES.put(DraftProblemKind.NOT_HTTPS, "The logo must start with \"https://\".");
        MESSAGES.put(DraftProblemKind.NOT_VARIANT, "A variant name is \"\" or matches ^[a-z0-9_]+(/[a-z0-9_]+)?$.");
        MESSAGES.put(DraftProblemKind.DUPLICATE_VARIANT, "Another variant has this name.");
        MESSAGES.put(DraftProblemKind.NOT_SIDE, "The side is \"server\" or \"client\".");
        MESSAGES.put(DraftProblemKind.NOT_PLATFORM, "This is not a runtime identifier.");
        MESSAGES.put(DraftProblemKind.OLD_PLATFORM, "\"server\" and \"client\" are sides, not platforms.");
        MESSAGES.put(DraftProblemKind.DUPLICATE_ENVIRONMENT, "Another entry of the variant has this side and platform.");
        MESSAGES.put(DraftProblemKind.NOT_DEPENDENCY_KEY, "This is not a dependency key.");
        MESSAGES.put(DraftProblemKind.DUPLICATE_DEPENDENCY, "Another dependency of the entry names this package.");
        MESSAGES.put(DraftProblemKind.IGNORED_FAKE_DEPENDENCY, "lip ignores this key.");
        MESSAGES.put(DraftProblemKind.NOT_FAKE_DEPENDENCY_RANGE, "The value of this key is \"*\".");
        MESSAGES.put(DraftProblemKind.NOT_RANGE, "This is not a version range.");
        MESSAGES.put(DraftProblemKind.NOT_ASSET_TYPE, "The type is one of " + String.join(", ", AssetDraft.TYPES) + ".");
        MESSAGES.put(DraftProblemKind.URLS_REQUIRED, "An asset of this type needs a URL.");
        MESSAGES.put(DraftProblemKind.NOT_HTTPS_URL, "A URL must start with \"https://\".");
        MESSAGES.put(DraftProblemKind.PLACE_NOT_ALLOWED, "Only an asset of type \"self\" or \"zip\" has place.");
        MESSAGES.put(DraftProblemKind.SECOND_MCMOD, "The entry has another asset of type \"mcmod\".");
        MESSAGES.put(DraftProblemKind.NOT_PATH, "This is not a relative path.");
        MESSAGES.put(DraftProblemKind.NOT_GLOB, "This is not a glob.");
        MESSAGES.put(DraftProblemKind.DEST_MUST_BE_DIRECTORY, "The dest must be \"\" or end with \"/\".");
        MESSAGES.put(DraftProblemKind.DEST_MUST_BE_FILE, "The dest must name a file.");
        MESSAGES.put(DraftProblemKind.NO_ENTRIES, "The variant has no entry.");
        MESSAGES.put(DraftProblemKind.NO_VARIANTS, "The package file has no variant.");
    }

    /** The text last read or saved, without a byte order mark; null for a new file. */
    private String text;
    private boolean bom;
    /** The value of {@link #text}. */
    private JsonObject written;
    private JsonObject current;

    /**
     * The draft of a {@code lip.toml}, or, for null, of a new one as {@code lip pkg init} writes it with an empty id.
     * Fails with {@code ERR_TOML_PARSE} when the text is not TOML.
     */
    Draft(byte[] text) throws LipException {
        if (text == null) {
            current = PackageDraft.create("").toJson();
            return;
        }
        bom = text.length >= 3 && text[0] == BOM[0] && text[1] == BOM[1] && text[2] == BOM[2];
        try {
            this.text = StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .onUnmappableCharacter(CodingErrorAction.REPORT)
                    .decode(ByteBuffer.wrap(text, bom ? 3 : 0, text.length - (bom ? 3 : 0))).toString();
            written = TomlJson.parse(this.text);
        } catch (CharacterCodingException e) {
            throw new LipException("ERR_TOML_PARSE", "The file is not valid UTF-8 text.", e);
        } catch (IllegalArgumentException e) {
            throw new LipException("ERR_TOML_PARSE", e.getMessage(), e);
        }
        current = written.deepCopy();
    }

    /** The problems of the values, each at its key; "" for the file as a whole. */
    public List<Issue> check() {
        List<Issue> issues = new ArrayList<>();
        PackageDraft draft;
        try {
            draft = PackageDraft.read(current);
        } catch (PackageDraftException e) {
            return Collections.singletonList(new Issue("", e.getMessage()));
        }
        add(issues, PackageDraftChecks.id(draft.id), "id");
        add(issues, PackageDraftChecks.version(draft.version), "version");
        add(issues, PackageDraftChecks.logo(draft.logo), "info", "logo");
        if (draft.variants.isEmpty()) add(issues, new DraftProblem(DraftProblemKind.NO_VARIANTS), "variants");
        List<String> names = new ArrayList<>();
        for (VariantDraft v : draft.variants) names.add(v.name);
        for (VariantDraft variant : draft.variants) {
            add(issues, PackageDraftChecks.variantName(variant.name, names), "variants", variant.name);
            if (variant.entries.isEmpty()) {
                add(issues, new DraftProblem(DraftProblemKind.NO_ENTRIES), "variants", variant.name);
            }
            for (int e = 0; e < variant.entries.size(); e++) {
                EntryDraft entry = variant.entries.get(e);
                String[] at = {"variants", variant.name, Integer.toString(e)};
                add(issues, PackageDraftChecks.side(entry.side), at, "side");
                add(issues, PackageDraftChecks.platform(entry, variant.entries), at, "platform");
                boolean modpack = false;
                for (DependencyDraft d : entry.dependencies) {
                    modpack |= d.key.equals(PackageFileParser.MODPACK_KEY);
                    DraftProblem key = PackageDraftChecks.dependencyKey(d, entry.dependencies);
                    add(issues, key != null ? key : PackageDraftChecks.dependencyRange(d), at, "deps", d.key);
                }
                for (int i = 0; i < entry.preserve.size(); i++) {
                    add(issues, PackageDraftChecks.glob(entry.preserve.get(i)), at, "preserve", Integer.toString(i));
                }
                for (int i = 0; i < entry.purge.size(); i++) {
                    add(issues, PackageDraftChecks.glob(entry.purge.get(i)), at, "purge", Integer.toString(i));
                }
                for (int a = 0; a < entry.assets.size(); a++) {
                    AssetDraft asset = entry.assets.get(a);
                    String[] in = {"variants", variant.name, Integer.toString(e), "assets", Integer.toString(a)};
                    add(issues, PackageDraftChecks.assetType(asset.type), in, "type");
                    add(issues, PackageDraftChecks.urls(asset), in, "urls");
                    for (int u = 0; u < asset.urls.size(); u++) {
                        add(issues, PackageDraftChecks.url(asset.urls.get(u)), in, "urls", Integer.toString(u));
                    }
                    add(issues, PackageDraftChecks.mcmod(asset, entry.assets, modpack), in, "type");
                    add(issues, PackageDraftChecks.placeAllowed(asset), in, "place");
                    for (int p = 0; p < asset.place.size(); p++) {
                        PlaceDraft place = asset.place.get(p);
                        add(issues, PackageDraftChecks.src(place), in, "place", Integer.toString(p), "src");
                        add(issues, PackageDraftChecks.dest(place), in, "place", Integer.toString(p), "dest");
                    }
                }
            }
        }
        // What only the file as a whole, its templates rendered, shows (prot/lip.toml.5.scd).
        if (issues.isEmpty()) {
            String document = PackageDraftChecks.document(current);
            if (document != null) issues.add(new Issue("", document));
        }
        return issues;
    }

    /**
     * Sets the value at a key to a TOML value, such as {@code "1.0.0"}, {@code ["a"]} or {@code { src = "a" }}, creating
     * the tables and arrays on the way; null removes it. Fails with {@code ERR_PKG_INVALID_ARGUMENT} when the key or the
     * value is not one, or the key goes through a value that is neither a table nor an array.
     */
    public void set(String key, String value) throws LipException {
        List<String> path = segments(key);
        JsonElement parsed = null;
        if (value != null) {
            try {
                JsonObject doc = value.indexOf('\n') >= 0 || value.indexOf('\r') >= 0 ? null
                        : TomlJson.parse("v = " + value);
                parsed = doc != null && doc.size() == 1 ? doc.get("v") : null;
            } catch (IllegalArgumentException e) {
                parsed = null;
            }
            if (parsed == null) throw invalid("'" + value + "' is not a TOML value.");
        }
        // Changed on a copy, so that a key that fails changes nothing.
        JsonObject changed = current.deepCopy();
        JsonElement node = changed;
        for (int i = 0; i < path.size() - 1; i++) {
            JsonElement next = child(node, path.get(i), key);
            if (next == null) {
                if (value == null) return;
                next = isIndex(path.get(i + 1)) ? new JsonArray() : new JsonObject();
                put(node, path.get(i), next, key);
            }
            node = next;
        }
        String last = path.get(path.size() - 1);
        JsonElement old = child(node, last, key);
        if (value != null) {
            put(node, last, parsed, key);
        } else if (node.isJsonObject()) {
            node.getAsJsonObject().remove(last);
        } else if (old != null) {
            node.getAsJsonArray().remove(Integer.parseInt(last));
        }
        current = changed;
    }

    /**
     * The text of the package file with the values set: the text read, unchanged where the values are, or written whole
     * when it cannot be kept; a byte order mark that it had is kept.
     */
    public byte[] save() {
        String saved;
        if (text != null && written.equals(current)) {
            saved = text;
        } else {
            String patched = text == null ? null : TomlPatcher.patch(text, written, current);
            saved = patched != null ? patched : TomlJson.serialize(current);
        }
        text = saved;
        written = current.deepCopy();
        byte[] body = saved.getBytes(StandardCharsets.UTF_8);
        if (!bom) return body;
        byte[] out = new byte[BOM.length + body.length];
        System.arraycopy(BOM, 0, out, 0, BOM.length);
        System.arraycopy(body, 0, out, BOM.length, body.length);
        return out;
    }

    private static void add(List<Issue> issues, DraftProblem problem, String... path) {
        if (problem == null || problem.kind == DraftProblemKind.IGNORED_FAKE_DEPENDENCY) return;
        String message = MESSAGES.get(problem.kind);
        if (problem.detail != null) message += " " + problem.detail;
        issues.add(new Issue(TomlJson.path(Arrays.asList(path)), message));
    }

    private static void add(List<Issue> issues, DraftProblem problem, String[] at, String... path) {
        String[] all = Arrays.copyOf(at, at.length + path.length);
        System.arraycopy(path, 0, all, at.length, path.length);
        add(issues, problem, all);
    }

    /** The segments of a dotted key, read as TOML reads the key of a key/value pair. */
    private static List<String> segments(String key) throws LipException {
        List<String> path = new ArrayList<>();
        JsonElement node;
        try {
            node = key == null || key.indexOf('\n') >= 0 || key.indexOf('\r') >= 0 ? null
                    : TomlJson.parse(key + " = " + KEY_SENTINEL);
        } catch (IllegalArgumentException e) {
            node = null;
        }
        // The key is read as the key of a pair whose value is the sentinel; anything else around it is not a key.
        while (node != null && node.isJsonObject() && node.getAsJsonObject().size() == 1) {
            Map.Entry<String, JsonElement> member = node.getAsJsonObject().entrySet().iterator().next();
            path.add(member.getKey());
            node = member.getValue();
        }
        if (node == null || path.isEmpty() || !node.isJsonPrimitive()
                || !node.getAsJsonPrimitive().isString() || !KEY_SENTINEL_VALUE.equals(node.getAsString())) {
            throw invalid("'" + key + "' is not a key.");
        }
        return path;
    }

    private static boolean isIndex(String segment) {
        if (segment.isEmpty() || segment.length() > 9) return false;
        for (int i = 0; i < segment.length(); i++) {
            if (segment.charAt(i) < '0' || segment.charAt(i) > '9') return false;
        }
        return true;
    }

    private static JsonElement child(JsonElement node, String segment, String key) throws LipException {
        if (node.isJsonObject()) return node.getAsJsonObject().get(segment);
        if (!node.isJsonArray() || !isIndex(segment)) throw invalid("'" + key + "' goes through a value that has no '"
                + segment + "'.");
        int index = Integer.parseInt(segment);
        return index < node.getAsJsonArray().size() ? node.getAsJsonArray().get(index) : null;
    }

    private static void put(JsonElement node, String segment, JsonElement value, String key) throws LipException {
        if (node.isJsonObject()) {
            node.getAsJsonObject().add(segment, value);
            return;
        }
        JsonArray array = node.getAsJsonArray();
        int index = Integer.parseInt(segment);
        if (index < array.size()) {
            array.set(index, value);
        } else if (index == array.size()) {
            array.add(value);
        } else {
            throw invalid("'" + key + "' names element " + index + " of an array of " + array.size() + ".");
        }
    }

    private static LipException invalid(String message) {
        return new LipException("ERR_PKG_INVALID_ARGUMENT", message);
    }
}
