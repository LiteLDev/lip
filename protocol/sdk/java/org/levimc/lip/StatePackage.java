// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

import java.util.List;
import java.util.Map;

/** An installed package in a state file. */
public final class StatePackage {
    public StatePackage(PackageFile manifest, String variant, boolean explicit, String ref,
            String commit, List<String> files, Map<String, String> assetData, String hooksConfirmed,
            List<OverriddenFile> overrides) { throw new UnsupportedOperationException(); }

    public PackageFile manifest() { throw new UnsupportedOperationException(); }

    public String variant() { throw new UnsupportedOperationException(); }

    public boolean explicit() { throw new UnsupportedOperationException(); }

    public String ref() { throw new UnsupportedOperationException(); }

    public String commit() { throw new UnsupportedOperationException(); }

    public List<String> files() { throw new UnsupportedOperationException(); }

    public Map<String, String> assetData() { throw new UnsupportedOperationException(); }

    public String hooksConfirmed() { throw new UnsupportedOperationException(); }

    public List<OverriddenFile> overrides() { throw new UnsupportedOperationException(); }
}
