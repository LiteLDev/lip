// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.ids;

/** A package spec, {@code <id>[#<variant>][@<version>]}: what a user names a package by. Immutable. */
public final class PackageSpec {
    /** The package id. */
    public String id() { throw new UnsupportedOperationException(); }

    /** The variant; "" for the default variant. */
    public String variant() { throw new UnsupportedOperationException(); }

    /** The version (or ref) after '@'; null for none. */
    public String version() { throw new UnsupportedOperationException(); }

    /** IllegalArgumentException when id is not a package id. */
    public PackageSpec(String id, String variant, String version) { throw new UnsupportedOperationException(); }

    /**
     * Reads a spec, its id expanded as a short dependency key is ({@link PackageId#expandShort}); IllegalArgumentException
     * when its id is not a package id.
     */
    public static PackageSpec parse(String s) { throw new UnsupportedOperationException(); }

    /** The identity {@code <id>[#<variant>]}, without the version. */
    public String identity() { throw new UnsupportedOperationException(); }
}
