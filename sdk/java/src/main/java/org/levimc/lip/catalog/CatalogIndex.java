package org.levimc.lip.catalog;

import java.time.Instant;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** A loaded catalogue index (prot/lip-sdk.3.scd, "catalog"). */
public final class CatalogIndex {
    private final List<Package> packages;
    private final Instant fetched;
    private final boolean stale;

    public CatalogIndex(List<Package> packages, Instant fetched, boolean stale) {
        this.packages = packages == null ? Collections.<Package>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(packages));
        this.fetched = fetched;
        this.stale = stale;
    }

    public List<Package> packages() {
        return packages;
    }

    public Instant fetched() {
        return fetched;
    }

    public boolean stale() {
        return stale;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof CatalogIndex)) return false;
        CatalogIndex other = (CatalogIndex) o;
        return stale == other.stale && packages.equals(other.packages) && Objects.equals(fetched, other.fetched);
    }

    @Override
    public int hashCode() {
        return Objects.hash(packages, fetched, stale);
    }
}
