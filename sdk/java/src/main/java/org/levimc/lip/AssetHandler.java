package org.levimc.lip;

import java.util.List;


/**
 * Handles non-built-in asset types (any asset type other than "self" and "zip") in two transactional phases and
 * discovers unowned content during {@code Lip.adopt} (protocol/lip-sdk.3.scd, "Host interfaces").
 */
public interface AssetHandler {
    boolean handles(String assetType);

    AssetPlanResult planInstall(AssetPlanRequest request, Cancel cancel) throws LipException;

    List<FileWrite> finalizeAssets(AssetFinalizeRequest request, Cancel cancel) throws LipException;

    List<AdoptedContent> scanUnowned(UnownedScanRequest request, Cancel cancel) throws LipException;
}
