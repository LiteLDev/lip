// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.curseforge;

import java.util.List;

/** A CurseForge project in a browsing feed (prot/lip-sdk.3.scd, "curseforge"). */
public final class CurseForgeProject {
    public CurseForgeProject(String id, String name, String summary, String owner, List<String> tags,
            List<String> gameVersions, Long downloads, String updated, String created, String url) { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String summary() { throw new UnsupportedOperationException(); }

    public String owner() { throw new UnsupportedOperationException(); }

    public List<String> tags() { throw new UnsupportedOperationException(); }

    public List<String> gameVersions() { throw new UnsupportedOperationException(); }

    public Long downloads() { throw new UnsupportedOperationException(); }

    public String updated() { throw new UnsupportedOperationException(); }

    public String created() { throw new UnsupportedOperationException(); }

    public String url() { throw new UnsupportedOperationException(); }
}
