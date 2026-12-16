// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

/** A package read from a local path (prot/lip-sdk.3.scd, {@code LocalPackage}), which {@link Engine#store} keeps. */
public final class LocalPackage {
    private LocalPackage() { throw new UnsupportedOperationException(); }

    /** The package is a LeviMC package (lip.toml or tooth.json, or a local package file), not content. */
    public static final String PACKAGE = "package";

    /** The id of the package. */
    public String id() { throw new UnsupportedOperationException(); }

    /** The version of the package. */
    public String version() { throw new UnsupportedOperationException(); }

    /** Its {@code info.name}: the mod name, the pack name, the level or file name; or null. */
    public String name() { throw new UnsupportedOperationException(); }

    /** {@code "mcmod"}, {@code "mcpack"}, {@code "mcaddon"}, {@code "mcworld"}, or {@link #PACKAGE}. */
    public String type() { throw new UnsupportedOperationException(); }

    /** A copy of the bytes of its package file: the lip.toml of a content package; of a LeviMC package, its lip.toml, else its tooth.json. */
    public byte[] manifest() { throw new UnsupportedOperationException(); }
}
