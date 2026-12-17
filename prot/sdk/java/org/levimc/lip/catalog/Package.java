// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;
import java.util.Map;

/** A mod as a client of the catalogue reads it (prot/lip-catalog.7.scd, "Members"). */
public final class Package {
    public Package(String identifier, String name, String description, String owner, String url,
            String license, String licenseFamily, List<String> tags, List<String> side, List<String> platform,
            Map<String, String> deps, long stars, Long downloads, double percentile, long heat,
            String updated, String created, long requiredBy, List<String> kinds, boolean modpack,
            Games games, List<String> versions, List<Variant> variants, String preferredVariant,
            List<Readme> readmes) { throw new UnsupportedOperationException(); }

    public String identifier() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String description() { throw new UnsupportedOperationException(); }

    public String owner() { throw new UnsupportedOperationException(); }

    public String url() { throw new UnsupportedOperationException(); }

    public String license() { throw new UnsupportedOperationException(); }

    public String licenseFamily() { throw new UnsupportedOperationException(); }

    public List<String> tags() { throw new UnsupportedOperationException(); }

    public List<String> side() { throw new UnsupportedOperationException(); }

    public List<String> platform() { throw new UnsupportedOperationException(); }

    public Map<String, String> deps() { throw new UnsupportedOperationException(); }

    public long stars() { throw new UnsupportedOperationException(); }

    public Long downloads() { throw new UnsupportedOperationException(); }

    public double percentile() { throw new UnsupportedOperationException(); }

    public long heat() { throw new UnsupportedOperationException(); }

    public String updated() { throw new UnsupportedOperationException(); }

    public String created() { throw new UnsupportedOperationException(); }

    public long requiredBy() { throw new UnsupportedOperationException(); }

    public List<String> kinds() { throw new UnsupportedOperationException(); }

    public boolean modpack() { throw new UnsupportedOperationException(); }

    public Games games() { throw new UnsupportedOperationException(); }

    public List<String> versions() { throw new UnsupportedOperationException(); }

    public List<Variant> variants() { throw new UnsupportedOperationException(); }

    public String preferredVariant() { throw new UnsupportedOperationException(); }

    public List<Readme> readmes() { throw new UnsupportedOperationException(); }
}
