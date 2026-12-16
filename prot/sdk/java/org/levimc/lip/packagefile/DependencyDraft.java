// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

/** A dependency of an {@link EntryDraft}: the key, {@code <package id>} or {@code <package id>#<variant>}, and the range. */
public final class DependencyDraft {
    public String key = "";

    public String range = "";

    public DependencyDraft() { throw new UnsupportedOperationException(); }

    public DependencyDraft(String key, String range) { throw new UnsupportedOperationException(); }

    /**
     * The package id of the key, without its variant: a name without '/' stands for a repository of LiteLDev
     * (prot/lip.toml.5.scd, "Keys").
     */
    public String id() { throw new UnsupportedOperationException(); }
}
