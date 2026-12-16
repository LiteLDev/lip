// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

/**
 * The checks of a dependency that read the network: whether its package exists, has its variant, and has a version
 * in its range.
 */
public final class DependencyChecks {
    private DependencyChecks() { throw new UnsupportedOperationException(); }

    public static RemoteCheck check(DependencyDraft dependency, PackageLookup lookup) { throw new UnsupportedOperationException(); }

    /** The variant of the key of a dependency: what follows its '#', or "". */
    public static String variant(String key) { throw new UnsupportedOperationException(); }
}
