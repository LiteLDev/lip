package org.levimc.lip.packagefile;

/** A member of {@code place} of an asset (protocol/lip.toml.5.scd, "Places"). */
public final class Place {
    private final String src;
    private final String dest;

    public Place(String src, String dest) {
        this.src = src;
        this.dest = dest;
    }

    public String src() {
        return src;
    }

    public String dest() {
        return dest;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof Place)) return false;
        Place other = (Place) o;
        return java.util.Objects.equals(src, other.src) && java.util.Objects.equals(dest, other.dest);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(src, dest);
    }

    @java.lang.Override
    public String toString() {
        return "Place{" + "src=" + src + ", " + "dest=" + dest + "}";
    }
}
