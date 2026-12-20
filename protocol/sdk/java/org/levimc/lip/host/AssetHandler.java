// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * Handles non-built-in asset types (any asset type other than "self" and "zip") in two transactional phases and
 * discovers unowned content during {@code Engine.adopt} (protocol/lip-sdk.3.scd, "Host interfaces").
 */
public interface AssetHandler {
    boolean handles(String assetType);

    AssetPlanResult planInstall(AssetPlanRequest request, Cancel cancel) throws LipException;

    List<FileWrite> finalizeAssets(AssetFinalizeRequest request, Cancel cancel) throws LipException;

    List<AdoptedContent> scanUnowned(UnownedScanRequest request, Cancel cancel) throws LipException;
}
