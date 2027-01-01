// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

import java.util.List;

/**
 * Handles non-built-in asset types (any asset type other than "self" and "zip") and discovers unowned content during
 * {@link Lip#adopt}.
 */
public interface AssetHandler {
    boolean handles(String assetType);

    AssetPlanResult planInstall(AssetPlanRequest request, Cancel cancel) throws LipException;

    List<FileWrite> finalizeAssets(AssetFinalizeRequest request, Cancel cancel) throws LipException;

    List<AdoptedContent> scanUnowned(UnownedScanRequest request, Cancel cancel) throws LipException;
}
