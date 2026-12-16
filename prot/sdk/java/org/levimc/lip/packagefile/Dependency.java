// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

/** A member of the {@code deps} of an entry (prot/lip.toml.5.scd, "Keys"), not a fake dependency. */
public final class Dependency {
    private Dependency() { throw new UnsupportedOperationException(); }

    /** The key, a short one expanded: {@code <id>} or {@code <id>#<variant>}; the game as written, {@code minecraft} or its alias {@code bds}. */
    public String key() { throw new UnsupportedOperationException(); }

    /** The version range. */
    public String range() { throw new UnsupportedOperationException(); }
}
