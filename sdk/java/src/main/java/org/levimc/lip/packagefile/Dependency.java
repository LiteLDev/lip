package org.levimc.lip.packagefile;

/** A member of the {@code deps} of an entry (protocol/lip.toml.5.scd, "Keys"), not a fake dependency. */
public final class Dependency {
    private final String key;
    private final String range;

    public Dependency(String key, String range) {
        this.key = key;
        this.range = range;
    }

    /** The key, a short one expanded: {@code <id>} or {@code <id>#<variant>}; the game as written, {@code minecraft} or its alias {@code bds}. */
    public String key() {
        return key;
    }

    /** The version range. */
    public String range() {
        return range;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof Dependency)) return false;
        Dependency other = (Dependency) o;
        return java.util.Objects.equals(key, other.key) && java.util.Objects.equals(range, other.range);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(key, range);
    }

    @java.lang.Override
    public String toString() {
        return "Dependency{" + "key=" + key + ", " + "range=" + range + "}";
    }
}
