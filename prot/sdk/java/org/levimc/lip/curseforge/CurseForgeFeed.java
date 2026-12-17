// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.curseforge;

import java.util.List;

/** One page of CurseForge browsing results (prot/lip-sdk.3.scd, "curseforge"). */
public final class CurseForgeFeed {
    public CurseForgeFeed(List<CurseForgeProject> items, long total) { throw new UnsupportedOperationException(); }

    public List<CurseForgeProject> items() { throw new UnsupportedOperationException(); }

    public long total() { throw new UnsupportedOperationException(); }
}
