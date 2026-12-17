// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.net.URI;

/** Options for opening a {@link CatalogClient} (prot/lip-sdk.3.scd, "catalog"). */
public final class CatalogOptions {
    public CatalogOptions(URI baseUrl, String side, String platform, int maxAge) { throw new UnsupportedOperationException(); }

    public URI baseUrl() { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public int maxAge() { throw new UnsupportedOperationException(); }
}
