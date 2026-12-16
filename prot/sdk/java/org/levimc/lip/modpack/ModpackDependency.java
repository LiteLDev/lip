// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modpack;

/**
 * A package installed from outside the instance, which the export depends on at its exact version instead of
 * embedding it.
 */
public final class ModpackDependency {
    private ModpackDependency() { throw new UnsupportedOperationException(); }

    /** Identifies it in a selection: "dependency:" and its identity. */
    public String id() { throw new UnsupportedOperationException(); }

    /** The package identity (id, then '#' and the variant when not ""). */
    public String identity() { throw new UnsupportedOperationException(); }

    /** The exact range of its version. */
    public String range() { throw new UnsupportedOperationException(); }

    /** Cannot be left out: LeviLamina. */
    public boolean required() { throw new UnsupportedOperationException(); }
}
