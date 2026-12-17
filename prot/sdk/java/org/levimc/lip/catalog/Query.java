// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;

/** Search, filter and sort criteria for {@link Catalog#search} (prot/lip-sdk.3.scd, "catalog"). */
public final class Query {
    public Query(String text, List<String> category, List<String> gameVersions, Facet tags,
            List<String> license, List<String> deps, List<String> authors,
            String loaderVersion, LoaderList loaders, String sort) { throw new UnsupportedOperationException(); }

    public String text() { throw new UnsupportedOperationException(); }

    public List<String> category() { throw new UnsupportedOperationException(); }

    public List<String> gameVersions() { throw new UnsupportedOperationException(); }

    public Facet tags() { throw new UnsupportedOperationException(); }

    public List<String> license() { throw new UnsupportedOperationException(); }

    public List<String> deps() { throw new UnsupportedOperationException(); }

    public List<String> authors() { throw new UnsupportedOperationException(); }

    public String loaderVersion() { throw new UnsupportedOperationException(); }

    public LoaderList loaders() { throw new UnsupportedOperationException(); }

    public String sort() { throw new UnsupportedOperationException(); }
}
