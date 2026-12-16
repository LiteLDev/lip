// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.ids;

/** The kind of a key of "deps" (prot/lip-package.7.scd, "Dependency kinds"); {@link Dependency#classify} tells it. */
public enum DependencyKind {
    /** A package to resolve and install. */
    NORMAL,
    /**
     * The game of the workspace: {@code github.com/LiteLDev/minecraft}, or its legacy alias {@code github.com/LiteLDev/bds};
     * satisfied by the game the host reports, never resolved from a repository.
     */
    VIRTUAL,
    /** {@code @modpack} or {@code @library}, compared case-sensitively: a marker, never resolved. */
    FAKE,
    /** Any other key that starts with '@', whatever its value: never resolved, and ignored. */
    IGNORED
}
