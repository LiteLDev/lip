// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.File;
import java.util.List;

/** Request passed to {@link AssetHandler#scanUnowned} during {@code Engine.adopt}. */
public final class UnownedScanRequest {
    public UnownedScanRequest(File workspace, String side, String platform,
            List<PackageAssetState> installed) { throw new UnsupportedOperationException(); }

    public File workspace() { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public List<PackageAssetState> installed() { throw new UnsupportedOperationException(); }
}
