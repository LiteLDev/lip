// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;
import java.util.Map;

/** One version of an offered variant with its dependency ranges (prot/lip-catalog.7.scd). */
public final class VariantVersion {
    public VariantVersion(String version, boolean prerelease, Map<String, String> deps,
            List<String> loaderRanges, List<String> gameRanges, List<String> games, boolean modpack) { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public boolean prerelease() { throw new UnsupportedOperationException(); }

    public Map<String, String> deps() { throw new UnsupportedOperationException(); }

    public List<String> loaderRanges() { throw new UnsupportedOperationException(); }

    public List<String> gameRanges() { throw new UnsupportedOperationException(); }

    public List<String> games() { throw new UnsupportedOperationException(); }

    public boolean modpack() { throw new UnsupportedOperationException(); }
}
