// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;
import java.util.Map;

/** The file of a mod (prot/lip-catalog.7.scd, "Members"). */
public final class Detail {
    public Detail(String id, String name, String description, String owner, String url, String repository,
            String license, List<String> tags, List<String> side, List<String> platform, Map<String, String> deps,
            long stars, Long downloads, String updated, String created, long requiredBy, List<String> kinds,
            Games games, DetailLatest latest, Map<String, DetailDependency> dependencies,
            List<DetailVersion> versions, List<Readme> readmes) { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String description() { throw new UnsupportedOperationException(); }

    public String owner() { throw new UnsupportedOperationException(); }

    public String url() { throw new UnsupportedOperationException(); }

    public String repository() { throw new UnsupportedOperationException(); }

    public String license() { throw new UnsupportedOperationException(); }

    public List<String> tags() { throw new UnsupportedOperationException(); }

    public List<String> side() { throw new UnsupportedOperationException(); }

    public List<String> platform() { throw new UnsupportedOperationException(); }

    public Map<String, String> deps() { throw new UnsupportedOperationException(); }

    public long stars() { throw new UnsupportedOperationException(); }

    public Long downloads() { throw new UnsupportedOperationException(); }

    public String updated() { throw new UnsupportedOperationException(); }

    public String created() { throw new UnsupportedOperationException(); }

    public long requiredBy() { throw new UnsupportedOperationException(); }

    public List<String> kinds() { throw new UnsupportedOperationException(); }

    public Games games() { throw new UnsupportedOperationException(); }

    public DetailLatest latest() { throw new UnsupportedOperationException(); }

    public Map<String, DetailDependency> dependencies() { throw new UnsupportedOperationException(); }

    public List<DetailVersion> versions() { throw new UnsupportedOperationException(); }

    public List<Readme> readmes() { throw new UnsupportedOperationException(); }
}
