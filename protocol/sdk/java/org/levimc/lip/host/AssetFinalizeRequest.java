// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.File;
import java.util.List;

/** Request passed to {@link AssetHandler#finalizeAssets}. */
public final class AssetFinalizeRequest {
    public AssetFinalizeRequest(File workspace, List<PackageAssetState> installed,
            List<PackageAssetState> uninstalled) { throw new UnsupportedOperationException(); }

    public File workspace() { throw new UnsupportedOperationException(); }

    public List<PackageAssetState> installed() { throw new UnsupportedOperationException(); }

    public List<PackageAssetState> uninstalled() { throw new UnsupportedOperationException(); }
}
