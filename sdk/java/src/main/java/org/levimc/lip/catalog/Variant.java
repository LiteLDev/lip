package org.levimc.lip.catalog;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** An offered variant of a package with its versions (prot/lip-catalog.7.scd, "Offered variants"). */
public final class Variant {
    private final String key;
    private final String packageArgument;
    private final List<VariantVersion> versions;

    public Variant(String key, String packageArgument, List<VariantVersion> versions) {
        this.key = key == null ? "" : key;
        this.packageArgument = packageArgument == null ? "" : packageArgument;
        this.versions = versions == null ? Collections.<VariantVersion>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(versions));
    }

    public String key() { return key; }
    public String packageArgument() { return packageArgument; }
    public List<VariantVersion> versions() { return versions; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Variant)) return false;
        Variant v = (Variant) o;
        return key.equals(v.key) && packageArgument.equals(v.packageArgument) && versions.equals(v.versions);
    }

    @Override
    public int hashCode() {
        return Objects.hash(key, packageArgument, versions);
    }
}
