// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import java.util.List;

/** A variant of a package file and its entries, in the order of the file. */
public final class VariantEntries {
    private VariantEntries() { throw new UnsupportedOperationException(); }

    /** The name of the variant; "" for the default variant. */
    public String name() { throw new UnsupportedOperationException(); }

    public List<Entry> entries() { throw new UnsupportedOperationException(); }
}
