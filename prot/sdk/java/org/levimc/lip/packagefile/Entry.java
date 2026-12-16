// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import java.util.List;

/** An entry of a variant of a package file (prot/lip.toml.5.scd, "Keys"). */
public final class Entry {
    private Entry() { throw new UnsupportedOperationException(); }

    /** "server" or "client". */
    public String side() { throw new UnsupportedOperationException(); }

    /** A runtime identifier. */
    public String platform() { throw new UnsupportedOperationException(); }

    /** The dependencies other than the fake ones, in the order of the file. */
    public List<Dependency> deps() { throw new UnsupportedOperationException(); }

    /** Whether the entry has the fake dependency {@code @modpack}: it is the entry of a modpack. */
    public boolean modpack() { throw new UnsupportedOperationException(); }

    public List<Asset> assets() { throw new UnsupportedOperationException(); }

    public List<String> preserve() { throw new UnsupportedOperationException(); }

    public List<String> purge() { throw new UnsupportedOperationException(); }

    public Hooks hooks() { throw new UnsupportedOperationException(); }
}
