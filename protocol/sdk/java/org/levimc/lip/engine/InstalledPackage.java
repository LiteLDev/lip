// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.engine;

import java.util.List;
import java.util.Map;

/** An installed package from the state file. */
public final class InstalledPackage {
    public InstalledPackage(String identity, String id, String variant, String version, String name,
            String description, String logo, List<String> tags, boolean explicit, String ref,
            List<String> files, Map<String, String> assetData) { throw new UnsupportedOperationException(); }

    public String identity() { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String variant() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String description() { throw new UnsupportedOperationException(); }

    public String logo() { throw new UnsupportedOperationException(); }

    public List<String> tags() { throw new UnsupportedOperationException(); }

    public boolean explicit() { throw new UnsupportedOperationException(); }

    public String ref() { throw new UnsupportedOperationException(); }

    public List<String> files() { throw new UnsupportedOperationException(); }

    public Map<String, String> assetData() { throw new UnsupportedOperationException(); }
}
