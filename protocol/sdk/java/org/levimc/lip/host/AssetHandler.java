// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Handles non-built-in asset types (any asset type other than "self" and "zip") and discovers unowned content during
 * {@code Engine.adopt}.
 */
public interface AssetHandler {
    boolean handles(String assetType);

    AssetPlanResult planInstall(AssetPlanRequest request, Cancel cancel) throws LipException;

    List<FileWrite> finalizeAssets(AssetFinalizeRequest request, Cancel cancel) throws LipException;

    List<AdoptedContent> scanUnowned(UnownedScanRequest request, Cancel cancel) throws LipException;
}
