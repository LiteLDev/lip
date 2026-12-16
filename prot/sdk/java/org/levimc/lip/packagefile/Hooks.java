// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import java.util.List;

/** The hook commands of an entry (prot/lip.toml.5.scd, "Keys"); a list is empty when the entry has none. */
public final class Hooks {
    private Hooks() { throw new UnsupportedOperationException(); }

    public List<String> preInstall() { throw new UnsupportedOperationException(); }

    public List<String> postInstall() { throw new UnsupportedOperationException(); }

    public List<String> preUninstall() { throw new UnsupportedOperationException(); }

    public List<String> postUninstall() { throw new UnsupportedOperationException(); }
}
