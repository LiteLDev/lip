// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;

/** Derived compatible game versions per side (prot/lip-catalog.7.scd, "Games"). */
public final class Games {
    public Games(List<String> server, List<String> client) { throw new UnsupportedOperationException(); }

    public List<String> server() { throw new UnsupportedOperationException(); }

    public List<String> client() { throw new UnsupportedOperationException(); }
}
