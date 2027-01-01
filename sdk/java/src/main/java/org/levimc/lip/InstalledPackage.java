package org.levimc.lip;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/** An installed package from the state file (protocol/lip-sdk.3.scd, "Lip"). */
public final class InstalledPackage {
    private final String identity, id, variant, version, ref;
    private final boolean explicit;
    private final List<String> files, tags;
    private final Map<String, String> assetData;
    private final String name, description, logo;

    public InstalledPackage(String identity, String id, String variant, String version, String name,
            String description, String logo, List<String> tags, boolean explicit, String ref,
            List<String> files, Map<String, String> assetData) {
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
        this.files = files == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(files));
        this.assetData = assetData == null || assetData.isEmpty() ? null
                : Collections.unmodifiableMap(new LinkedHashMap<>(assetData));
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
    public Map<String, String> assetData() { return assetData; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof InstalledPackage)) return false;
        InstalledPackage other = (InstalledPackage) o;
        return explicit == other.explicit && Objects.equals(identity, other.identity)
                && Objects.equals(id, other.id) && Objects.equals(variant, other.variant)
                && Objects.equals(version, other.version) && Objects.equals(name, other.name)
                && Objects.equals(description, other.description) && Objects.equals(logo, other.logo)
                && tags.equals(other.tags) && Objects.equals(ref, other.ref)
                && files.equals(other.files) && Objects.equals(assetData, other.assetData);
    }

    @Override
    public int hashCode() {
        return Objects.hash(identity, version, explicit, ref, assetData);
    }
}
