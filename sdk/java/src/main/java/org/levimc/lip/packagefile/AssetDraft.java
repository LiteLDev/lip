package org.levimc.lip.packagefile;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/** An asset of an {@link EntryDraft}. */
public final class AssetDraft {
    /** The types of assets, in the order of prot/lip.toml.5.scd. */
    public static final List<String> TYPES = Collections.unmodifiableList(
            Arrays.asList("self", "zip", "mcmod", "mcpack", "mcaddon", "mcworld"));

    /** Whether an asset of the type may have place: "self" and "zip". */
    public static boolean allowsPlace(String type) {
        return !(type.equals("mcmod") || type.equals("mcpack") || type.equals("mcaddon") || type.equals("mcworld"));
    }

    public String type = "self";

    public List<String> urls = new ArrayList<>();

    public List<PlaceDraft> place = new ArrayList<>();

    /**
     * The src of an embedded asset (prot/lip.toml.5.scd, "Keys"): the file of the archive of the package that the
     * asset is; null when the asset has none.
     */
    public String src;

    /** The asset as it was read; null for a new one. */
    public JsonObject source;

    public AssetDraft() {
    }

    static AssetDraft read(JsonElement node, String path) {
        if (node == null || !node.isJsonObject()) throw PackageDraft.wrong(path, "a table");
        JsonObject obj = node.getAsJsonObject();
        AssetDraft asset = new AssetDraft();
        asset.type = PackageDraft.string(obj, "type", path + ".type");
        asset.urls = PackageDraft.strings(obj, "urls", path + ".urls");
        asset.src = obj.has("src") ? PackageDraft.string(obj, "src", path + ".src") : null;
        asset.source = obj;
        if (obj.has("place")) {
            if (!obj.get("place").isJsonArray()) throw PackageDraft.wrong(path + ".place", "an array of tables");
            JsonArray place = obj.get("place").getAsJsonArray();
            for (int i = 0; i < place.size(); i++) {
                String at = path + ".place[" + i + "]";
                if (!place.get(i).isJsonObject()) throw PackageDraft.wrong(at, "a table");
                JsonObject member = place.get(i).getAsJsonObject();
                PlaceDraft p = new PlaceDraft(PackageDraft.string(member, "src", at + ".src"),
                        PackageDraft.string(member, "dest", at + ".dest"));
                p.source = member;
                asset.place.add(p);
            }
        }
        return asset;
    }

    JsonObject toJson(JsonObject source) {
        JsonObject result = source == null ? new JsonObject() : source.deepCopy();
        PackageDraft.setRequired(result, "type", type);
        // urls is ignored for "self", but kept when it is there.
        if (!type.equals("self") || result.has("urls")) PackageDraft.setList(result, "urls", urls);
        if (src != null && !src.isEmpty()) result.addProperty("src", src);
        else result.remove("src");

        JsonArray place = new JsonArray();
        for (PlaceDraft member : this.place) {
            JsonObject value = member.source == null ? new JsonObject() : member.source.deepCopy();
            value.addProperty("src", member.src);
            value.addProperty("dest", member.dest);
            place.add(value);
        }
        JsonElement current = result.get("place");
        boolean emptyBefore = current != null && current.isJsonArray() && current.getAsJsonArray().size() == 0;
        if (place.size() > 0 || emptyBefore && allowsPlace(type)) {
            if (!place.equals(current)) result.add("place", place);
        } else {
            result.remove("place");
        }
        return result;
    }
}
