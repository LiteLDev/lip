package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Included and excluded values of a tag filter (prot/lip-sdk.3.scd, "catalog"). */
public final class Facet {
    private final List<String> include;
    private final List<String> exclude;

    public Facet(List<String> include, List<String> exclude) {
        this.include = include == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(include));
        this.exclude = exclude == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(exclude));
    }

    public List<String> include() { return include; }
    public List<String> exclude() { return exclude; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Facet)) return false;
        Facet f = (Facet) o;
        return include.equals(f.include) && exclude.equals(f.exclude);
    }

    @Override
    public int hashCode() {
        return Objects.hash(include, exclude);
    }
}
