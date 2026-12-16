// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import java.util.List;

/** An asset of an entry (prot/lip.toml.5.scd, "Keys"). */
public final class Asset {
    private Asset() { throw new UnsupportedOperationException(); }

    /** "self", "zip", "mcmod", "mcpack", "mcaddon" or "mcworld". */
    public String type() { throw new UnsupportedOperationException(); }

    public List<String> urls() { throw new UnsupportedOperationException(); }

    /** The file of the archive of the package that is the asset (an embedded asset); null when none. */
    public String src() { throw new UnsupportedOperationException(); }

    public List<Place> place() { throw new UnsupportedOperationException(); }
}
