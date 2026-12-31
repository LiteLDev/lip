// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.packagefile;

import java.util.List;

/** One entry of a variant. */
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
