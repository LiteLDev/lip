package org.levimc.lip.engine;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;

/** One installed package. */
public final class InstalledPackage {
    private final String identity, id, variant, version, source, commit;

    /** The identity: the id, with {@code #variant} when the variant is not "". */
    public String identity() {
        return identity;
    }

    /** The id of the package. */
    public String id() {
        return id;
    }

    /** The variant of the package; "" for the default one. */
    public String variant() {
        return variant;
    }

    /** The installed version. */
    public String version() {
        return version;
    }

    /** Where it was installed from, as the state file records it ({@code ref}). */
    public String source() {
        return source;
    }

    /** The git commit it was installed from; null when it was not installed from a repository. */
    public String commit() {
        return commit;
    }

    private final String ref;

    /** The {@code ref} of lip-sdk(3): {@link #source()}. */
    public String ref() {
        return ref;
    }

    private final boolean explicit;

    /** Whether it is explicitly installed. */
    public boolean explicit() {
        return explicit;
    }

    private final boolean remote;

    /** Whether its source is a remote repository (a GitHub id, curseforge.com/*, LeviLamina), not a file or URL. */
    public boolean remote() {
        return remote;
    }

    private final List<String> files;

    /** The files of the workspace that it owns, relative to the workspace. */
    public List<String> files() {
        return files;
    }

    private final JsonObject manifest;

    /** Its package file, as the state file records it. */
    public JsonObject manifest() {
        return manifest;
    }

    private final String name, description, logo;

    /** The {@code info} of its package file: name, description and logo (an https URL), each null when absent. */
    public String name() {
        return name;
    }

    /** The {@code info} of its package file: name, description and logo (an https URL), each null when absent. */
    public String description() {
        return description;
    }

    /** The {@code info} of its package file: name, description and logo (an https URL), each null when absent. */
    public String logo() {
        return logo;
    }

    private final List<String> tags;

    /** The {@code info.tags} of its package file, empty when absent. */
    public List<String> tags() {
        return tags;
    }

    private final boolean fromToothJson;

    /**
     * Whether its package file was read from a tooth.json, as the state file records it (state.json(5),
     * {@code x-levilauncher-read-from}, written with {@link Engine#legacyRoleVariants}); false when it records nothing.
     */
    public boolean fromToothJson() {
        return fromToothJson;
    }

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
