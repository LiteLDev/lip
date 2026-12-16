// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

/** A file of another package that an installed package overrode (prot/state.json.5.scd, {@code overrides}). */
public final class Override {
    private Override() { throw new UnsupportedOperationException(); }

    /** Workspace-relative and '/'-separated. */
    public String path() { throw new UnsupportedOperationException(); }

    /** The identity of the package whose file it was. */
    public String owner() { throw new UnsupportedOperationException(); }

    /** The SHA-256 of the saved copy in {@code .lip/overrides/<backup>}. */
    public String backup() { throw new UnsupportedOperationException(); }

    /** Whether the saved copy had mode 0755 off Windows. */
    public boolean executable() { throw new UnsupportedOperationException(); }
}
