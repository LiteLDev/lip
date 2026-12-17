package org.levimc.lip.catalog;

import java.util.Objects;

/** The latest version and variant offered by a mod file (prot/lip-catalog.7.scd, "Members"). */
public final class DetailLatest {
    private final String version;
    private final String variant;

    public DetailLatest(String version, String variant) {
        this.version = version == null ? "" : version;
        this.variant = variant == null ? "" : variant;
    }

    public String version() {
        return version;
    }

    public String variant() {
        return variant;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof DetailLatest)) return false;
        DetailLatest d = (DetailLatest) o;
        return version.equals(d.version) && variant.equals(d.variant);
    }

    @Override
    public int hashCode() {
        return Objects.hash(version, variant);
    }
}
