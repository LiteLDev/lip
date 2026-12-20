// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.util.List;
import java.util.Map;

/**
 * One package's files, asset types and persisted {@code asset_data} passed to
 * {@link AssetHandler#finalizeAssets} and {@link AssetHandler#scanUnowned}.
 */
public final class PackageAssetState {
    public PackageAssetState(String identity, List<String> files, List<String> assetTypes,
            Map<String, String> assetData) { throw new UnsupportedOperationException(); }

    public String identity() { throw new UnsupportedOperationException(); }

    public List<String> files() { throw new UnsupportedOperationException(); }

    public List<String> assetTypes() { throw new UnsupportedOperationException(); }

    public Map<String, String> assetData() { throw new UnsupportedOperationException(); }
}
