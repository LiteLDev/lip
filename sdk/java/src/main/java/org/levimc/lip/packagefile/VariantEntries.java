package org.levimc.lip.packagefile;

import java.util.List;

/** A variant of a package file and its entries, in the order of the file. */
public final class VariantEntries {
    private final String name;
    private final List<Entry> entries;

    public VariantEntries(String name, List<Entry> entries) {
        this.name = name;
        this.entries = entries == null ? java.util.Collections.emptyList()
                : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(entries));
    }

    /** The name of the variant; "" for the default variant. */
    public String name() {
        return name;
    }

    public List<Entry> entries() {
        return entries;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof VariantEntries)) return false;
        VariantEntries other = (VariantEntries) o;
        return java.util.Objects.equals(name, other.name) && java.util.Objects.equals(entries, other.entries);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(name, entries);
    }

    @java.lang.Override
    public String toString() {
        return "VariantEntries{" + "name=" + name + ", " + "entries=" + entries + "}";
    }
}
