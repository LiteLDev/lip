package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Map;

/** An entry of a variant of a {@link PackageDraft} (prot/lip.toml.5.scd, "Keys"). */
final class EntryDraft {
    /** The names of the hooks, in the order of prot/lip.toml.5.scd. */
    public static final List<String> HOOK_NAMES = Collections.unmodifiableList(
            Arrays.asList("pre_install", "post_install", "pre_uninstall", "post_uninstall"));

    public String side = "server";

    public String platform = "win-x64";

    public List<DependencyDraft> dependencies = new ArrayList<>();

    public List<AssetDraft> assets = new ArrayList<>();

    public List<String> preserve = new ArrayList<>();

    public List<String> purge = new ArrayList<>();

    public List<String> preInstall = new ArrayList<>();

    public List<String> postInstall = new ArrayList<>();

    public List<String> preUninstall = new ArrayList<>();

    public List<String> postUninstall = new ArrayList<>();

    /** The entry as it was read, whose other keys {@link PackageDraft#toJson} keeps; null for a new entry. */
    public JsonObject source;

    public EntryDraft() {
    }

    /** The commands of a hook, by its index in {@link #HOOK_NAMES}. */
    public List<String> hook(int index) {
        switch (index) {
            case 0: return preInstall;
            case 1: return postInstall;
            case 2: return preUninstall;
            default: return postUninstall;
        }
    }

    static EntryDraft read(JsonElement node, String path) {
        if (node == null || !node.isJsonObject()) throw PackageDraft.wrong(path, "a table");
        JsonObject obj = node.getAsJsonObject();
        EntryDraft entry = new EntryDraft();
        entry.side = PackageDraft.string(obj, "side", path + ".side");
        entry.platform = PackageDraft.string(obj, "platform", path + ".platform");
        entry.preserve = PackageDraft.strings(obj, "preserve", path + ".preserve");
        entry.purge = PackageDraft.strings(obj, "purge", path + ".purge");
        entry.source = obj;
        JsonObject deps = PackageDraft.object(obj, "deps", path + ".deps");
        if (deps != null) {
            for (Map.Entry<String, JsonElement> d : deps.entrySet()) {
                if (!Json.isString(d.getValue())) throw PackageDraft.wrong(path + ".deps[\"" + d.getKey() + "\"]", "a string");
                entry.dependencies.add(new DependencyDraft(d.getKey(), d.getValue().getAsString()));
            }
        }
        if (obj.has("assets")) {
            if (!obj.get("assets").isJsonArray()) throw PackageDraft.wrong(path + ".assets", "an array of tables");
            JsonArray assets = obj.get("assets").getAsJsonArray();
            for (int i = 0; i < assets.size(); i++) entry.assets.add(AssetDraft.read(assets.get(i), path + ".assets[" + i + "]"));
        }
        JsonObject hooks = PackageDraft.object(obj, "hooks", path + ".hooks");
        if (hooks != null) {
            for (int i = 0; i < HOOK_NAMES.size(); i++) {
                entry.hook(i).addAll(PackageDraft.strings(hooks, HOOK_NAMES.get(i), path + ".hooks." + HOOK_NAMES.get(i)));
            }
        }
        return entry;
    }

    /** The entry as written: {@code source} with the keys of the entry set, or a new table. */
    JsonObject toJson(JsonObject source) {
        JsonObject result = source == null ? new JsonObject() : source.deepCopy();
        PackageDraft.setRequired(result, "side", side);
        PackageDraft.setRequired(result, "platform", platform);

        JsonObject deps = new JsonObject();
        for (DependencyDraft d : dependencies) if (!d.key.isEmpty()) deps.addProperty(d.key, d.range);
        JsonElement current = result.get("deps");
        if (deps.size() > 0 || current != null && current.isJsonObject() && current.getAsJsonObject().size() == 0) {
            if (!deps.equals(current)) result.add("deps", deps);
        } else {
            result.remove("deps");
        }

        JsonElement sourceAssets = source == null ? null : source.get("assets");
        JsonArray assets = new JsonArray();
        for (AssetDraft asset : this.assets) assets.add(asset.toJson(asset.source));
        if (assets.size() > 0 || sourceAssets != null && sourceAssets.isJsonArray() && sourceAssets.getAsJsonArray().size() == 0) {
            if (!assets.equals(result.get("assets"))) result.add("assets", assets);
        } else {
            result.remove("assets");
        }

        PackageDraft.setList(result, "preserve", preserve);
        PackageDraft.setList(result, "purge", purge);

        JsonElement h = result.get("hooks");
        boolean had = h != null && h.isJsonObject();
        JsonObject hooks = had ? h.getAsJsonObject() : new JsonObject();
        boolean emptyHooks = had && hooks.size() == 0;
        for (int i = 0; i < HOOK_NAMES.size(); i++) PackageDraft.setList(hooks, HOOK_NAMES.get(i), hook(i));
        if (hooks.size() > 0 || emptyHooks) {
            if (!had) result.add("hooks", hooks);
        } else {
            result.remove("hooks");
        }
        return result;
    }
}
