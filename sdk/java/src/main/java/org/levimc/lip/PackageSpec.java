package org.levimc.lip;

import java.util.Objects;

import org.levimc.lip.internal.Ids;

/** A parsed remote repository spec (protocol/lip-sdk.3.scd, "Lip"). */
public final class PackageSpec {
    private final String id;
    private final String variant;
    private final String version;

    public PackageSpec(String id, String variant, String version) {
        this.id = id == null ? "" : id;
        this.variant = variant == null ? "" : variant;
        this.version = version == null || version.isEmpty() ? null : version;
    }

    public String id() {
        return id;
    }

    public String variant() {
        return variant;
    }

    public String version() {
        return version;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof PackageSpec)) return false;
        PackageSpec p = (PackageSpec) o;
        return id.equals(p.id) && variant.equals(p.variant) && Objects.equals(version, p.version);
    }

    @Override
    public int hashCode() {
        return Objects.hash(id, variant, version);
    }

    @Override
    public String toString() {
        return Ids.identity(id, variant) + (version == null ? "" : "@" + version);
    }
}
