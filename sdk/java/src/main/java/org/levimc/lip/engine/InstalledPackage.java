package org.levimc.lip.engine;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;

/** One installed package. */
public final class InstalledPackage {
    public final String identity, id, variant, version, source, commit;
    /** The {@code ref} of lip-sdk(3): {@link #source}. */
    public final String ref;
    public final boolean explicit;
    /** Whether its source is a remote repository (a GitHub id, curseforge.com/*, LeviLamina), not a file or URL. */
    public final boolean remote;
    public final List<String> files;
    public final JsonObject manifest;
    /** The {@code info} of its package file: name, description and logo (an https URL), each null when absent. */
    public final String name, description, logo;
    /** The {@code info.tags} of its package file, empty when absent. */
    public final List<String> tags;
    /**
     * Whether its package file was read from a tooth.json, as the state file records it (state.json(5),
     * {@code x-levilauncher-read-from}, written with {@link Engine#legacyRoleVariants}); false when it records nothing.
     */
    public final boolean fromToothJson;
    private final Map<String, String> deps;

    InstalledPackage(StateFile.Pkg p, String side, String platform) {
        identity = p.identity();
        id = p.manifest.id;
        variant = p.variant;
        version = p.manifest.version;
        source = p.ref;
        ref = p.ref;
        commit = p.commit;
        explicit = p.explicit;
        boolean repo;
        try {
            repo = Source.parse(p.ref).kind == Source.Kind.REPO;
        } catch (PackageException e) {
            repo = false;
        }
        remote = repo;
        files = p.files;
        manifest = p.manifest.json;
        JsonObject info = manifest.has("info") && manifest.get("info").isJsonObject() ? manifest.getAsJsonObject("info") : null;
        name = infoString(info, "name");
        description = infoString(info, "description");
        logo = infoString(info, "logo");
        List<String> t = new ArrayList<>();
        JsonElement tagList = info == null ? null : info.get("tags");
        if (tagList != null && tagList.isJsonArray()) {
            for (JsonElement tag : tagList.getAsJsonArray()) {
                if (tag.isJsonPrimitive() && tag.getAsJsonPrimitive().isString()) t.add(tag.getAsString());
            }
        }
        tags = Collections.unmodifiableList(t);
        JsonElement readFrom = manifest.get(Resolver.READ_FROM);
        fromToothJson = readFrom != null && readFrom.isJsonPrimitive() && ToothCompat.FILE.equals(readFrom.getAsString());
        Manifest.Entry e = p.manifest.entry(p.variant, side, platform);
        deps = Collections.unmodifiableMap(e == null ? Collections.<String, String>emptyMap() : e.deps);
    }

    private static String infoString(JsonObject info, String member) {
        JsonElement v = info == null ? null : info.get(member);
        return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isString() ? v.getAsString() : null;
    }

    /** The dependencies of its entry ("id" or "id#variant" to range). */
    public Map<String, String> deps() {
        return deps;
    }

    /** The mod name, from the {@code mods/<name>/manifest.json} it owns; or null. */
    public String modName() {
        return Resolver.modName(files);
    }
}
