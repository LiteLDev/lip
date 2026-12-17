// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;

/** An offered variant of a package with its versions (prot/lip-catalog.7.scd, "Offered variants"). */
public final class Variant {
    public Variant(String key, String packageArgument, List<VariantVersion> versions) { throw new UnsupportedOperationException(); }

    public String key() { throw new UnsupportedOperationException(); }

    public String packageArgument() { throw new UnsupportedOperationException(); }

    public List<VariantVersion> versions() { throw new UnsupportedOperationException(); }
}
