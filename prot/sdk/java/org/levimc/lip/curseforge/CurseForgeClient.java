// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.curseforge;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** Client of the CurseForge API (prot/lip-sdk.3.scd, "curseforge"). */
public final class CurseForgeClient {
    private CurseForgeClient() { throw new UnsupportedOperationException(); }

    public String apiKey() { throw new UnsupportedOperationException(); }

    public List<String> packages(long project, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public CurseForgeFeed browse(String search, int sort, int index, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
