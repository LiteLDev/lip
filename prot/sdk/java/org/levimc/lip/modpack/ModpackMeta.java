// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modpack;

/** What the package file of a modpack says about it (prot/lip-sdk.3.scd, "modpack": {@code ModpackMeta}). */
public final class ModpackMeta {
    /** The meta of a modpack; each value is trimmed, and null is "". */
    public ModpackMeta(String id, String version, String name, String description) { throw new UnsupportedOperationException(); }

    /** The meta without a description. */
    public ModpackMeta(String id, String version, String name) { throw new UnsupportedOperationException(); }

    /** The defaults for an instance named {@code name}: id modpack.local/&lt;slug&gt;, version 1.0.0. */
    public static ModpackMeta defaults(String name) { throw new UnsupportedOperationException(); }

    /** The package id of the modpack. */
    public String id() { throw new UnsupportedOperationException(); }

    /** Its version. */
    public String version() { throw new UnsupportedOperationException(); }

    /** Its {@code info.name}, "" for none. */
    public String name() { throw new UnsupportedOperationException(); }

    /** Its {@code info.description}, "" for none. */
    public String description() { throw new UnsupportedOperationException(); }
}
