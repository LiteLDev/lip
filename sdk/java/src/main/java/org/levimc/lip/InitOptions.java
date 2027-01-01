package org.levimc.lip;

/** The options of {@link Lip#initPackage}. */
public final class InitOptions {
    private final String id;

    public InitOptions(String id) {
        this.id = id;
    }

    /** The package id of the package (protocol/lip-package.7.scd, "Package ids"). */
    public String id() {
        return id;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof InitOptions)) return false;
        InitOptions other = (InitOptions) o;
        return java.util.Objects.equals(id, other.id);
    }

    @Override
    public int hashCode() {
        return java.util.Objects.hash(id);
    }

    @Override
    public String toString() {
        return "InitOptions{" + "id=" + id + "}";
    }
}
