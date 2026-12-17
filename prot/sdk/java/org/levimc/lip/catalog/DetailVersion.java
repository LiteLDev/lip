// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;
import java.util.Map;

/** One version in a mod file (prot/lip-catalog.7.scd, "Members"). */
public final class DetailVersion {
    public DetailVersion(String version, Integer format, String released,
            Map<String, List<Entry>> variants, Games games, List<String> clientBuilds) { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public Integer format() { throw new UnsupportedOperationException(); }

    public String released() { throw new UnsupportedOperationException(); }

    public Map<String, List<Entry>> variants() { throw new UnsupportedOperationException(); }

    public Games games() { throw new UnsupportedOperationException(); }

    public List<String> clientBuilds() { throw new UnsupportedOperationException(); }
}
