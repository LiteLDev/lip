// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.util.List;
import java.util.Map;

/**
 * One package's files, asset types and persisted {@code asset_data} passed to {@link AssetHandler#finalizeAssets} and
 * {@link AssetHandler#scanUnowned}.
 */
public final class PackageAssetState {
    public PackageAssetState(String identity, List<String> files, List<String> assetTypes,
            Map<String, String> assetData) { throw new UnsupportedOperationException(); }

    public String identity() { throw new UnsupportedOperationException(); }

    public List<String> files() { throw new UnsupportedOperationException(); }

    public List<String> assetTypes() { throw new UnsupportedOperationException(); }

    public Map<String, String> assetData() { throw new UnsupportedOperationException(); }
}
