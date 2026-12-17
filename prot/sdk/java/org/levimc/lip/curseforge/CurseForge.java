// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.curseforge;

import java.util.List;
import java.util.Map;

import org.levimc.lip.host.Host;

/** Operations of the module {@code curseforge} (prot/lip-sdk.3.scd, "curseforge"; prot/lip-package.7.scd). */
public final class CurseForge {
    private CurseForge() { throw new UnsupportedOperationException(); }

    public static CurseForgeClient open(String apiKey, Host host) { throw new UnsupportedOperationException(); }

    public static String fileVersion(long fileId, int releaseType) { throw new UnsupportedOperationException(); }

    public static Map<Long, List<Long>> fileGroups(List<CurseForgeFile> files) { throw new UnsupportedOperationException(); }
}
