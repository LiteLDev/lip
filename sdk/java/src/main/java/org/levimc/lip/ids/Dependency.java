package org.levimc.lip.ids;

/**
 * A key of "deps" classified (lip-package(7), "Dependency kinds"), in this order:
 * <ol>
 * <li>fake: {@code @modpack}, whose value must be {@code "*"};</li>
 * <li>short: a key without '/' is expanded to {@code github.com/LiteLDev/<key>}, its '#' variant kept, and classified
 * again;</li>
 * <li>virtual: {@code github.com/LiteLDev/minecraft}, and its legacy alias {@code github.com/LiteLDev/bds[#v]}, read as
 * minecraft with the build hint v, compared ASCII case-insensitively;</li>
 * <li>normal: any other key.</li>
 * </ol>
 * Immutable.
 */
public final class Dependency {
    /** The fake dependency that marks a modpack, and its only value. */
    public static final String MODPACK_KEY = "@modpack", MODPACK_VALUE = "*";
    /** The build hints of a bds key. */
    public static final String BUILD_WINDOWS = "windows", BUILD_LINUX = "linux";

    /** The key as written. */
    public final String key;
    public final DependencyKind kind;
    /** Whether the key is short, without '/', which {@link #expanded} expands. */
    public final boolean isShort;
    /** The key with a short name expanded ({@link PackageId#expandShort}). */
    public final String expanded;
    /** The package id it depends on: {@link PackageId#MINECRAFT} for a virtual key; null for the fake one. */
    public final String id;
    /** The variant of a normal key ("" for the default); null for the other kinds. */
    public final String variant;
    /**
     * The build hint of a virtual key: the variant of a bds key ("windows", "linux"), "" without one and for minecraft;
     * null for the other kinds.
     */
    public final String buildHint;

    private Dependency(String key, DependencyKind kind, boolean isShort, String expanded, String id, String variant,
                       String buildHint) {
        this.key = key;
        this.kind = kind;
        this.isShort = isShort;
        this.expanded = expanded;
        this.id = id;
        this.variant = variant;
        this.buildHint = buildHint;
    }

    /**
     * Classifies a key of "deps" with its value. IllegalArgumentException, with the reason, for a key that is not
     * valid: {@code @modpack} with a value other than "*", another key that starts with '@', minecraft with a variant,
     * bds with a variant other than "", "windows" and "linux", and a normal key whose id is not a package id or whose
     * variant is "" after a '#'.
     */
    public static Dependency classify(String key, String value) {
        if (key == null) throw new IllegalArgumentException("no key");
        if (MODPACK_KEY.equals(key)) {
            if (!MODPACK_VALUE.equals(value)) {
                throw new IllegalArgumentException("the value of '" + MODPACK_KEY + "' must be \"" + MODPACK_VALUE
                        + "\", not '" + value + "'");
            }
            return new Dependency(key, DependencyKind.FAKE, false, key, null, null, null);
        }
        String expanded = PackageId.expandShort(key);
        boolean isShort = !expanded.equals(key);
        int hash = expanded.indexOf('#');
        String id = hash < 0 ? expanded : expanded.substring(0, hash);
        String variant = hash < 0 ? "" : expanded.substring(hash + 1);
        if (PackageId.equalsAscii(id, PackageId.BDS)) {
            if (!variant.isEmpty() && !BUILD_WINDOWS.equals(variant) && !BUILD_LINUX.equals(variant)) {
                throw new IllegalArgumentException("'" + key + "': bds takes the variant \"\", \"" + BUILD_WINDOWS
                        + "\" or \"" + BUILD_LINUX + "\", not '" + variant + "'");
            }
            return new Dependency(key, DependencyKind.VIRTUAL, isShort, expanded, PackageId.MINECRAFT, null, variant);
        }
        if (PackageId.equalsAscii(id, PackageId.MINECRAFT)) {
            if (hash >= 0) throw new IllegalArgumentException("'" + key + "': minecraft takes no variant");
            return new Dependency(key, DependencyKind.VIRTUAL, isShort, expanded, PackageId.MINECRAFT, null, "");
        }
        String reason = PackageId.check(id);
        if (reason != null) throw new IllegalArgumentException("'" + key + "' is not a dependency key: " + reason);
        if (hash >= 0 && variant.isEmpty()) throw new IllegalArgumentException("'" + key + "' names an empty variant");
        return new Dependency(key, DependencyKind.NORMAL, isShort, expanded, id, variant, null);
    }

    /** Null when the entry key = value of "deps" is valid ({@link #classify}), else an English reason. */
    public static String check(String key, String value) {
        try {
            classify(key, value);
            return null;
        } catch (IllegalArgumentException e) {
            return e.getMessage();
        }
    }

    @Override
    public String toString() {
        return kind + " " + key;
    }
}
