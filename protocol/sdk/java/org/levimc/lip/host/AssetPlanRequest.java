// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.File;

/** Request passed to {@link AssetHandler#planInstall} during early validation. */
public final class AssetPlanRequest {
    public AssetPlanRequest(File workspace, String packageIdentity, String packageVersion,
            String assetType, String assetHint, ArchiveReader archive, String existingState) { throw new UnsupportedOperationException(); }

    public File workspace() { throw new UnsupportedOperationException(); }

    public String packageIdentity() { throw new UnsupportedOperationException(); }

    public String packageVersion() { throw new UnsupportedOperationException(); }

    public String assetType() { throw new UnsupportedOperationException(); }

    public String assetHint() { throw new UnsupportedOperationException(); }

    public ArchiveReader archive() { throw new UnsupportedOperationException(); }

    public String existingState() { throw new UnsupportedOperationException(); }
}
