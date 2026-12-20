// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

import java.util.List;

/** Installed packages split into explicit and implicit {@code <identity>@<version>} lists (protocol/lip-list.1.scd). */
public final class InstalledList {
    public InstalledList(List<String> explicit, List<String> implicit) { throw new UnsupportedOperationException(); }

    public List<String> explicit() { throw new UnsupportedOperationException(); }

    public List<String> implicit() { throw new UnsupportedOperationException(); }
}
