// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;

/** A license family and its SPDX identifiers (prot/lip-sdk.3.scd, "catalog"). */
public final class LicenseFacet {
    public LicenseFacet(String family, List<String> ids) { throw new UnsupportedOperationException(); }

    public String family() { throw new UnsupportedOperationException(); }

    public List<String> ids() { throw new UnsupportedOperationException(); }
}
