// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

import java.util.List;

/** One entry of a variant (protocol/lip.toml.5.scd, "Keys"). */
public final class Entry {
    public Entry(String side, String platform, List<Dependency> deps, boolean modpack,
            List<Asset> assets, List<String> preserve, List<String> purge, Hooks hooks) { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public List<Dependency> deps() { throw new UnsupportedOperationException(); }

    public boolean modpack() { throw new UnsupportedOperationException(); }

    public List<Asset> assets() { throw new UnsupportedOperationException(); }

    public List<String> preserve() { throw new UnsupportedOperationException(); }

    public List<String> purge() { throw new UnsupportedOperationException(); }

    public Hooks hooks() { throw new UnsupportedOperationException(); }
}
