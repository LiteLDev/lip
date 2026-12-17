// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;

/** Available filter values across a list of packages (prot/lip-sdk.3.scd, "catalog"). */
public final class Facets {
    public Facets(List<String> category, List<String> gameVersions, List<String> tags,
            List<LicenseFacet> license, List<String> deps, List<String> authors) { throw new UnsupportedOperationException(); }

    public List<String> category() { throw new UnsupportedOperationException(); }

    public List<String> gameVersions() { throw new UnsupportedOperationException(); }

    public List<String> tags() { throw new UnsupportedOperationException(); }

    public List<LicenseFacet> license() { throw new UnsupportedOperationException(); }

    public List<String> deps() { throw new UnsupportedOperationException(); }

    public List<String> authors() { throw new UnsupportedOperationException(); }
}
