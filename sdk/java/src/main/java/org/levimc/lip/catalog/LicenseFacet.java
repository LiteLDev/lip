package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** A license family and its SPDX identifiers (prot/lip-sdk.3.scd, "catalog"). */
public final class LicenseFacet {
    private final String family;
    private final List<String> ids;

    public LicenseFacet(String family, List<String> ids) {
        this.family = family == null ? "" : family;
        this.ids = ids == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(ids));
    }

    public String family() { return family; }
    public List<String> ids() { return ids; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof LicenseFacet)) return false;
        LicenseFacet l = (LicenseFacet) o;
        return family.equals(l.family) && ids.equals(l.ids);
    }

    @Override
    public int hashCode() {
        return Objects.hash(family, ids);
    }
}
