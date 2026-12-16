package org.levimc.lip.ids;

/**
 * A package spec, {@code <id>[#<variant>][@<version>]}: what a user names a package by. Immutable.
 */
public final class PackageSpec {
    final String id;
    /** The package id. */
    public String id() {
        return id;
    }
    final String variant;
    /** The variant; "" for the default variant. */
    public String variant() {
        return variant;
    }
    final String version;
    /** The version (or ref) after '@'; null for none. */
    public String version() {
        return version;
    }

    public PackageSpec(String id, String variant, String version) {
        String reason = PackageId.check(id);
        if (reason != null) throw new IllegalArgumentException("'" + id + "' is not a package id: " + reason);
        this.id = id;
        this.variant = variant == null ? "" : variant;
        this.version = version == null || version.isEmpty() ? null : version;
    }

    /**
     * Reads a spec, its id expanded as a short dependency key is ({@link PackageId#expandShort}); IllegalArgumentException
     * when its id is not a package id.
     */
    public static PackageSpec parse(String s) {
        if (s == null) throw new IllegalArgumentException("no package spec");
        int at = s.indexOf('@');
        String version = at < 0 ? null : s.substring(at + 1);
        String rest = PackageId.expandShort(at < 0 ? s : s.substring(0, at));
        int hash = rest.indexOf('#');
        return new PackageSpec(hash < 0 ? rest : rest.substring(0, hash), hash < 0 ? "" : rest.substring(hash + 1), version);
    }

    /** The identity {@code <id>[#<variant>]}, without the version. */
    public String identity() {
        return variant.isEmpty() ? id : id + "#" + variant;
    }

    @Override
    public String toString() {
        return identity() + (version == null ? "" : "@" + version);
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof PackageSpec)) return false;
        PackageSpec p = (PackageSpec) o;
        return id.equals(p.id) && variant.equals(p.variant) && (version == null ? p.version == null : version.equals(p.version));
    }

    @Override
    public int hashCode() {
        return (id.hashCode() * 31 + variant.hashCode()) * 31 + (version == null ? 0 : version.hashCode());
    }
}
