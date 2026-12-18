package org.levimc.lip.engine;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/** An installed package from the state file (prot/lip-sdk.3.scd, "engine"). */
public final class InstalledPackage {
    private final String identity, id, variant, version, source, commit, ref;
    private final boolean explicit, remote, fromToothJson;
    private final List<String> files, worlds, tags;
    private final JsonObject manifest;
    private final String name, description, logo;
    private final Map<String, String> deps;

    public InstalledPackage(String identity, String id, String variant, String version, String name,
            String description, String logo, List<String> tags, boolean explicit, String ref,
            List<String> files) {
        this(identity, id, variant, version, name, description, logo, tags, explicit, ref, files, null);
    }

    public InstalledPackage(String identity, String id, String variant, String version, String name,
            String description, String logo, List<String> tags, boolean explicit, String ref,
            List<String> files, List<String> worlds) {
        this.identity = identity;
        this.id = id;
        this.variant = variant == null ? "" : variant;
        this.version = version;
        this.name = name;
        this.description = description;
        this.logo = logo;
        this.tags = tags == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(tags));
        this.explicit = explicit;
        this.ref = ref == null ? "" : ref;
        this.source = this.ref;
        this.commit = null;
        this.remote = false;
        this.files = files == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(files));
        this.worlds = worlds == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(worlds));
        this.manifest = null;
        this.fromToothJson = false;
        this.deps = Collections.emptyMap();
    }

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
        worlds = p.worlds;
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

    public String identity() { return identity; }
    public String id() { return id; }
    public String variant() { return variant; }
    public String version() { return version; }
    public String name() { return name; }
    public String description() { return description; }
    public String logo() { return logo; }
    public List<String> tags() { return tags; }
    public boolean explicit() { return explicit; }
    public String ref() { return ref; }
    public List<String> files() { return files; }
    public List<String> worlds() { return worlds; }

    String source() { return source; }
    String commit() { return commit; }
    boolean remote() { return remote; }
    JsonObject manifest() { return manifest; }
    boolean fromToothJson() { return fromToothJson; }
    Map<String, String> deps() { return deps; }
    String modName() { return Resolver.modName(files); }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof InstalledPackage)) return false;
        InstalledPackage other = (InstalledPackage) o;
        return explicit == other.explicit && Objects.equals(identity, other.identity)
                && Objects.equals(id, other.id) && Objects.equals(variant, other.variant)
                && Objects.equals(version, other.version) && Objects.equals(name, other.name)
                && Objects.equals(description, other.description) && Objects.equals(logo, other.logo)
                && tags.equals(other.tags) && Objects.equals(ref, other.ref) && files.equals(other.files);
    }

    @Override
    public int hashCode() {
        return Objects.hash(identity, version, explicit, ref);
    }
}
