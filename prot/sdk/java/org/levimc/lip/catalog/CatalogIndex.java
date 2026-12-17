// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.time.Instant;
import java.util.List;

/** A loaded catalogue index (prot/lip-sdk.3.scd, "catalog"). */
public final class CatalogIndex {
    public CatalogIndex(List<Package> packages, Instant fetched, boolean stale) { throw new UnsupportedOperationException(); }

    public List<Package> packages() { throw new UnsupportedOperationException(); }

    public Instant fetched() { throw new UnsupportedOperationException(); }

    public boolean stale() { throw new UnsupportedOperationException(); }
}
