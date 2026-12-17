// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.curseforge;

import java.time.Instant;
import java.util.List;

/** Metadata of one file of a CurseForge project for {@link CurseForge#fileGroups}. */
public final class CurseForgeFile {
    public CurseForgeFile(long id, String fileName, int releaseType, List<String> gameVersions, Instant fileDate) { throw new UnsupportedOperationException(); }

    public long id() { throw new UnsupportedOperationException(); }

    public String fileName() { throw new UnsupportedOperationException(); }

    public int releaseType() { throw new UnsupportedOperationException(); }

    public List<String> gameVersions() { throw new UnsupportedOperationException(); }

    public Instant fileDate() { throw new UnsupportedOperationException(); }
}
