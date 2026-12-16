// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.ids;

/**
 * A key of "deps" classified (prot/lip-package.7.scd, "Dependency kinds"), in this order: fake ({@code @modpack}, whose
 * value must be {@code "*"}); short (a key without '/' is expanded to {@code github.com/LiteLDev/<key>}, its '#'
 * variant kept, and classified again); virtual ({@code github.com/LiteLDev/minecraft}, and its legacy alias
 * {@code github.com/LiteLDev/bds[#v]}, read as minecraft with the build hint v, compared ASCII case-insensitively);
 * normal (any other key). Immutable.
 */
public final class Dependency {
    private Dependency() { throw new UnsupportedOperationException(); }

    /** The fake dependency that marks a modpack, and its only value. */
    public static final String MODPACK_KEY = "@modpack";

    /** The fake dependency that marks a modpack, and its only value. */
    public static final String MODPACK_VALUE = "*";

    /** The build hints of a bds key. */
    public static final String BUILD_WINDOWS = "windows";

    /** The build hints of a bds key. */
    public static final String BUILD_LINUX = "linux";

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

    /**
     * Classifies a key of "deps" with its value. IllegalArgumentException, with the reason, for a key that is not
     * valid: {@code @modpack} with a value other than "*", another key that starts with '@', minecraft with a variant,
     * bds with a variant other than "", "windows" and "linux", and a normal key whose id is not a package id or whose
     * variant is "" after a '#'.
     */
    public static Dependency classify(String key, String value) { throw new UnsupportedOperationException(); }

    /** Null when the entry key = value of "deps" may be written, else an English reason: {@code @modpack} must be "*". */
    public static String check(String key, String value) { throw new UnsupportedOperationException(); }
}
