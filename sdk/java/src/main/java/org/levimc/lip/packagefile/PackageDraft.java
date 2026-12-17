package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonPrimitive;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;

/**
 * What the user edits of a package file (prot/lip.toml.5.scd, "Keys"), as written: each string is the template as
 * written, not its rendering. Every text is what the user typed; an empty optional text stands for a key that is not
 * written.
 *
 * <p>A draft read from a {@code lip.toml} ({@link #read}) keeps the value it was read from, so that {@link #toJson}
 * changes only what the draft changed: keys that the draft has no field for keep their values.
 */
final class PackageDraft {
    public String id = "";

    public String version = "";

    public String name = "";

    public String description = "";

    public List<String> tags = new ArrayList<>();

    public String logo = "";

    public List<VariantDraft> variants = new ArrayList<>();

    /** An empty draft; {@link #create} is what {@code lip pkg init} writes. */
    public PackageDraft() {
    }

    /**
     * What {@code lip pkg init} writes (prot/lip-pkg.1.scd), with the id given: the version 0.1.0 and one entry of the
     * default variant for the server on win-x64.
     */
    public static PackageDraft create(String id) {
        PackageDraft draft = new PackageDraft();
        draft.id = id;
        draft.version = "0.1.0";
        VariantDraft variant = new VariantDraft();
        variant.entries.add(new EntryDraft());
        draft.variants.add(variant);
        return draft;
    }

    /**
     * The draft of a {@code lip.toml} as written ({@link TomlJson#parse}). Throws {@link PackageDraftException} when a
     * key that the draft has a field for holds a value of another type.
     */
    public static PackageDraft read(JsonObject written) {
        // A file of another format, such as a newer one, is not one the draft can write.
        if (written.has(PackageFileParser.FORMAT_KEY)
                && !isLong(written.get(PackageFileParser.FORMAT_KEY), PackageFileParser.FORMAT)) {
            throw new PackageDraftException(PackageFileParser.FORMAT_KEY + " is not " + PackageFileParser.FORMAT + ".");
        }
        PackageDraft draft = new PackageDraft();
        draft.id = string(written, "id", "id");
        draft.version = string(written, "version", "version");
        JsonObject info = object(written, "info", "info");
        if (info != null) {
            draft.name = string(info, "name", "info.name");
            draft.description = string(info, "description", "info.description");
            draft.tags = strings(info, "tags", "info.tags");
            draft.logo = string(info, "logo", "info.logo");
        }
        JsonObject variants = object(written, "variants", "variants");
        if (variants != null) {
            for (Map.Entry<String, JsonElement> v : variants.entrySet()) {
                String path = "variants[\"" + v.getKey() + "\"]";
                if (!v.getValue().isJsonArray()) throw wrong(path, "an array of tables");
                VariantDraft variant = new VariantDraft();
                variant.name = v.getKey();
                JsonArray entries = v.getValue().getAsJsonArray();
                for (int i = 0; i < entries.size(); i++) {
                    variant.entries.add(EntryDraft.read(entries.get(i), path + "[" + i + "]"));
                }
                draft.variants.add(variant);
            }
        }
        return draft;
    }

    /**
     * The {@code lip.toml} as written with the values of the draft: {@code original}, when not null, with the keys of
     * the draft set to its values, and those that it leaves empty removed, every other key kept as it is; format is 4.
     * {@code original} is not changed.
     */
    public JsonObject toJson(JsonObject original) {
        JsonObject result = original == null ? new JsonObject() : original.deepCopy();
        result.addProperty(PackageFileParser.FORMAT_KEY, PackageFileParser.FORMAT);
        result.addProperty("id", id);
        result.addProperty("version", version);

        // A key that is set keeps its place among the keys; a new one goes after them, so the keys of a new file are
        // in the order of prot/lip.toml.5.scd.
        JsonElement existing = result.get("info");
        boolean had = existing != null && existing.isJsonObject();
        JsonObject info = had ? existing.getAsJsonObject() : new JsonObject();
        // A table that was empty already stays.
        boolean emptyInfo = had && info.size() == 0;
        setText(info, "name", name);
        setText(info, "description", description);
        setList(info, "tags", tags);
        setText(info, "logo", logo);
        if (info.size() == 0 && !emptyInfo) {
            result.remove("info");
        } else if (!had) {
            result.add("info", info);
        }

        // Each entry keeps the other keys of the entry it was read from.
        JsonObject out = new JsonObject();
        for (VariantDraft variant : variants) {
            JsonArray entries = new JsonArray();
            for (EntryDraft entry : variant.entries) entries.add(entry.toJson(entry.source));
            out.add(variant.name, entries);
        }
        result.add("variants", out);
        return result;
    }

    /** {@link #toJson(JsonObject)} of a new file. */
    public JsonObject toJson() {
        return toJson(null);
    }

    private static boolean isLong(JsonElement v, long n) {
        if (v == null || !v.isJsonPrimitive() || !v.getAsJsonPrimitive().isNumber()) return false;
        try {
            return v.getAsBigDecimal().longValueExact() == n && v.getAsBigDecimal().scale() <= 0;
        } catch (ArithmeticException e) {
            return false;
        }
    }

    /** Sets a string key, or removes it when the text is empty. */
    /** Sets a required key; one that is missing stays missing while the text is empty. */
    static void setRequired(JsonObject obj, String key, String text) {
        if (!text.isEmpty() || obj.has(key)) obj.addProperty(key, text);
    }

    static void setText(JsonObject obj, String key, String text) {
        JsonElement current = obj.get(key);
        if (text.isEmpty()) {
            obj.remove(key);
        } else if (!(Json.isString(current) && current.getAsString().equals(text))) {
            obj.addProperty(key, text);
        }
    }

    /** Sets an array of strings, without its empty strings; removes it when nothing is left, unless it is []. */
    static void setList(JsonObject obj, String key, List<String> items) {
        List<String> list = new ArrayList<>();
        for (String item : items) if (!item.isEmpty()) list.add(item);
        JsonElement current = obj.get(key);
        if (list.isEmpty()) {
            if (!(current != null && current.isJsonArray() && current.getAsJsonArray().size() == 0)) obj.remove(key);
            return;
        }
        JsonArray array = new JsonArray();
        for (String item : list) array.add(new JsonPrimitive(item));
        if (array.equals(current)) return;
        obj.add(key, array);
    }

    static String string(JsonObject obj, String key, String path) {
        if (!obj.has(key)) return "";
        JsonElement v = obj.get(key);
        if (!Json.isString(v)) throw wrong(path, "a string");
        return v.getAsString();
    }

    static List<String> strings(JsonObject obj, String key, String path) {
        List<String> result = new ArrayList<>();
        if (!obj.has(key)) return result;
        if (!obj.get(key).isJsonArray()) throw wrong(path, "an array of strings");
        JsonArray array = obj.get(key).getAsJsonArray();
        for (int i = 0; i < array.size(); i++) {
            if (!Json.isString(array.get(i))) throw wrong(path + "[" + i + "]", "a string");
            result.add(array.get(i).getAsString());
        }
        return result;
    }

    static JsonObject object(JsonObject obj, String key, String path) {
        if (!obj.has(key)) return null;
        if (!obj.get(key).isJsonObject()) throw wrong(path, "a table");
        return obj.get(key).getAsJsonObject();
    }

    static PackageDraftException wrong(String path, String type) {
        return new PackageDraftException(path + " is not " + type + ".");
    }
}
