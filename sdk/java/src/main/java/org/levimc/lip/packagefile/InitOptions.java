package org.levimc.lip.packagefile;

/** The options of {@link PackageFile#init}. */
public final class InitOptions {
    private final String id;

    public InitOptions(String id) {
        this.id = id;
    }

    /** The package id of the package (protocol/lip-package.7.scd, "Package ids"). */
    public String id() {
        return id;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof InitOptions)) return false;
        InitOptions other = (InitOptions) o;
        return java.util.Objects.equals(id, other.id);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(id);
    }

    @java.lang.Override
    public String toString() {
        return "InitOptions{" + "id=" + id + "}";
    }
}
