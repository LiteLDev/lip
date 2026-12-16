package org.levimc.lip.ids;

/**
 * A key of "deps" classified (lip-package(7), "Dependency kinds"), in this order:
 * <ol>
 * <li>fake: {@code @modpack} marks a modpack and {@code @library} a prerequisite library, compared
 * case-sensitively, each with the value {@code "*"} only; ignored: any other key that starts with '@', whatever its
 * value;</li>
 * <li>short: a key without '/' is expanded to {@code github.com/LiteLDev/<key>}, its '#' variant kept, and classified
 * again;</li>
 * <li>virtual: {@code github.com/LiteLDev/minecraft[#v]}, the canonical name, and its legacy alias
 * {@code github.com/LiteLDev/bds[#v]}, read as {@code minecraft[#v]}, v being "", "windows" or "linux", the build
 * hint; compared ASCII case-insensitively;</li>
 * <li>normal: any other key, resolved from its source.</li>
 * </ol>
 * Immutable.
 */
public final class Dependency {
    /** The fake dependency that marks a modpack, and its only value. */
    public static final String MODPACK_KEY = "@modpack", MODPACK_VALUE = "*";
    /** The fake dependency that marks a prerequisite library (its value is {@link #MODPACK_VALUE}, "*"). */
    public static final String LIBRARY_KEY = "@library";
    /**
     * Transitional: the GitHub addresses whose package files are read as if they declared {@code @library = "*"}, an
     * implicit {@link #LIBRARY_KEY}, until their released package files declare it: github.com/LiteLDev/LeviLamina,
     * CrashLogger, bedrock-runtime-data, PeEditor and PreLoader. An address leaves the list once its released package
     * file declares it, and the list goes once all do.
     */
    public static final java.util.List<String> IMPLICIT_LIBRARY = java.util.Collections.unmodifiableList(java.util.Arrays.asList(
            "github.com/LiteLDev/LeviLamina",
            "github.com/LiteLDev/CrashLogger",
            "github.com/LiteLDev/bedrock-runtime-data",
            "github.com/LiteLDev/PeEditor",
            "github.com/LiteLDev/PreLoader"));

    /**
     * Whether the package id (a variant after '#' ignored) with these deps declares {@code @library = "*"}: in deps,
     * or implicitly when id is one of {@link #IMPLICIT_LIBRARY}, compared as package ids are (ASCII
     * case-insensitively; prot/lip-package.7.scd, "Dependency kinds"). A marker only: it
     * changes nothing in resolution. deps may be null.
     */
    public static boolean declaresLibrary(String id, java.util.Map<String, String> deps) {
        if (deps != null && MODPACK_VALUE.equals(deps.get(LIBRARY_KEY))) return true;
        if (id == null) return false;
        int hash = id.indexOf('#');
        String bare = hash < 0 ? id : id.substring(0, hash);
        for (String known : IMPLICIT_LIBRARY) if (PackageId.equalsAscii(bare, known)) return true;
        return false;
    }

    /** The build hints of a virtual key other than "". */
    public static final String BUILD_WINDOWS = "windows", BUILD_LINUX = "linux";

    final String key;
    /** The key as written. */
    public String key() {
        return key;
    }
    final DependencyKind kind;
    public DependencyKind kind() {
        return kind;
    }
    final boolean isShort;
    /** Whether the key is short, without '/', which {@link #expanded} expands. */
    public boolean isShort() {
        return isShort;
    }
    final String expanded;
    /** The key with a short name expanded ({@link PackageId#expandShort}). */
    public String expanded() {
        return expanded;
    }
    final String id;
    /** The package id it depends on: {@link PackageId#MINECRAFT} for a virtual key; null for a fake or an ignored one. */
    public String id() {
        return id;
    }
    final String variant;
    /** The variant of a normal key ("" for the default); null for the other kinds. */
    public String variant() {
        return variant;
    }
    final String buildHint;
    /**
     * The build hint of a virtual key: its variant ("windows", "linux"), "" without one; null for the other kinds.
     */
    public String buildHint() {
        return buildHint;
    }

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
     * valid: {@code @modpack} or {@code @library} with a value other than "*", minecraft or bds with a variant other
     * than "", "windows" and "linux", a key with a '#' and nothing after it, and a normal key whose id is not a
     * package id. Another key that starts with '@' is of the kind IGNORED, whatever its value.
     */
    public static Dependency classify(String key, String value) {
        if (key == null) throw new IllegalArgumentException("no key");
        if (key.startsWith("@")) {
            if ((MODPACK_KEY.equals(key) || LIBRARY_KEY.equals(key)) && !MODPACK_VALUE.equals(value)) {
                throw new IllegalArgumentException("the value of '" + key + "' must be \"" + MODPACK_VALUE
                        + "\", not '" + value + "'");
            }
            DependencyKind kind = MODPACK_KEY.equals(key) || LIBRARY_KEY.equals(key) ? DependencyKind.FAKE : DependencyKind.IGNORED;
            return new Dependency(key, kind, false, key, null, null, null);
        }
        String expanded = PackageId.expandShort(key);
        boolean isShort = !expanded.equals(key);
        int hash = expanded.indexOf('#');
        String id = hash < 0 ? expanded : expanded.substring(0, hash);
        String variant = hash < 0 ? "" : expanded.substring(hash + 1);
        if (hash >= 0 && variant.isEmpty()) {
            throw new IllegalArgumentException("'" + key + "' names an empty variant: the default one is written without '#'");
        }
        if (PackageId.equalsAscii(id, PackageId.BDS) || PackageId.equalsAscii(id, PackageId.MINECRAFT)) {
            if (!variant.isEmpty() && !BUILD_WINDOWS.equals(variant) && !BUILD_LINUX.equals(variant)) {
                throw new IllegalArgumentException("'" + key + "': the game takes the variant \"\", \"" + BUILD_WINDOWS
                        + "\" or \"" + BUILD_LINUX + "\", not '" + variant + "'");
            }
            return new Dependency(key, DependencyKind.VIRTUAL, isShort, expanded, PackageId.MINECRAFT, null, variant);
        }
        String reason = PackageId.check(id);
        if (reason != null) throw new IllegalArgumentException("'" + key + "' is not a dependency key: " + reason);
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

    /**
     * Whether the key is of the kind {@link DependencyKind#IGNORED}: one that starts with '@' other than
     * {@link #MODPACK_KEY} and {@link #LIBRARY_KEY}, compared case-sensitively.
     */
    public boolean ignored() {
        return kind == DependencyKind.IGNORED;
    }

    /**
     * The key that a writer writes for a virtual key, {@code github.com/LiteLDev/minecraft} or
     * {@code github.com/LiteLDev/minecraft#<build hint>} (so {@code bds#linux} is {@code minecraft#linux}); null for
     * the other kinds.
     */
    public String canonical() {
        if (kind != DependencyKind.VIRTUAL) return null;
        return buildHint.isEmpty() ? PackageId.MINECRAFT : PackageId.MINECRAFT + "#" + buildHint;
    }

    @Override
    public String toString() {
        return kind + " " + key;
    }
}
