// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.ids;

/**
 * A key of "deps" classified (prot/lip-package.7.scd, "Dependency kinds"), in this order: fake ({@code @modpack} marks a
 * modpack and {@code @library} a prerequisite library, compared case-sensitively, each with the value {@code "*"}
 * only); ignored (any other key that starts with '@', whatever its value); short (a key without '/' is expanded to
 * {@code github.com/LiteLDev/<key>}, its '#' variant kept, and classified again); virtual
 * ({@code github.com/LiteLDev/minecraft[#v]}, the canonical name, and its legacy alias
 * {@code github.com/LiteLDev/bds[#v]}, read as {@code minecraft[#v]}, v being "", "windows" or "linux", the build
 * hint; compared ASCII case-insensitively); normal (any other key, resolved from its source). Immutable.
 */
public final class Dependency {
    private Dependency() { throw new UnsupportedOperationException(); }

    /** The fake dependency that marks a modpack, and its only value. */
    public static final String MODPACK_KEY = "@modpack";

    /** The fake dependency that marks a modpack, and its only value. */
    public static final String MODPACK_VALUE = "*";

    /** The fake dependency that marks a prerequisite library (its value is {@link #MODPACK_VALUE}, "*"). */
    public static final String LIBRARY_KEY = "@library";

    /**
     * Transitional: the GitHub addresses whose package files are read as if they declared {@code @library = "*"}, an
     * implicit {@link #LIBRARY_KEY}, until their released package files declare it: github.com/LiteLDev/LeviLamina,
     * CrashLogger, bedrock-runtime-data, PeEditor and PreLoader. An address leaves the list once its released package
     * file declares it, and the list goes once all do.
     */
    public static final java.util.List<String> IMPLICIT_LIBRARY;
    static { if (true) throw new UnsupportedOperationException(); }

    /**
     * Whether the package id (a variant after '#' ignored) with these deps declares {@code @library = "*"}: in deps,
     * or implicitly when id is one of {@link #IMPLICIT_LIBRARY}, compared as package ids are (ASCII
     * case-insensitively; prot/lip-package.7.scd, "Dependency kinds"). A marker only: it
     * changes nothing in resolution. deps may be null.
     */
    public static boolean declaresLibrary(String id, java.util.Map<String, String> deps) { throw new UnsupportedOperationException(); }

    /** The build hints of a virtual key other than "". */
    public static final String BUILD_WINDOWS = "windows";

    /** The build hints of a virtual key other than "". */
    public static final String BUILD_LINUX = "linux";

    /** The key as written. */
    public String key() { throw new UnsupportedOperationException(); }

    public DependencyKind kind() { throw new UnsupportedOperationException(); }

    /** Whether the key is short, without '/', which {@link #expanded} expands. */
    public boolean isShort() { throw new UnsupportedOperationException(); }

    /** The key with a short name expanded ({@link PackageId#expandShort}). */
    public String expanded() { throw new UnsupportedOperationException(); }

    /** The package id it depends on: {@link PackageId#MINECRAFT} for a virtual key; null for a fake or an ignored one. */
    public String id() { throw new UnsupportedOperationException(); }

    /** The variant of a normal key ("" for the default); null for the other kinds. */
    public String variant() { throw new UnsupportedOperationException(); }

    /**
     * The build hint of a virtual key: its variant ("windows", "linux"), "" without one; null for the other kinds.
     */
    public String buildHint() { throw new UnsupportedOperationException(); }

    /**
     * Classifies a key of "deps" with its value. IllegalArgumentException, with the reason, for a key that is not
     * valid: {@code @modpack} or {@code @library} with a value other than "*", minecraft or bds with a variant other
     * than "", "windows" and "linux", a key with a '#' and nothing after it, and a normal key whose id is not a
     * package id. Another key that starts with '@' is of the kind IGNORED, whatever its value.
     */
    public static Dependency classify(String key, String value) { throw new UnsupportedOperationException(); }

    /** Null when the entry key = value of "deps" may be written, else an English reason: {@code @modpack} must be "*". */
    public static String check(String key, String value) { throw new UnsupportedOperationException(); }

    /**
     * Whether the key is of the kind {@link DependencyKind#IGNORED}: one that starts with '@' other than
     * {@link #MODPACK_KEY} and {@link #LIBRARY_KEY}, compared case-sensitively.
     */
    public boolean ignored() { throw new UnsupportedOperationException(); }

    /**
     * The key that a writer writes for a virtual key, {@code github.com/LiteLDev/minecraft} or
     * {@code github.com/LiteLDev/minecraft#<build hint>} (so {@code bds#linux} is {@code minecraft#linux}); null for
     * the other kinds.
     */
    public String canonical() { throw new UnsupportedOperationException(); }
}
