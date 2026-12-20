// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.io.File;
import java.util.List;

/** Request passed to {@link AssetHandler#finalizeAssets} inside the active transaction before commit. */
public final class AssetFinalizeRequest {
    public AssetFinalizeRequest(File workspace, List<PackageAssetState> installed,
            List<PackageAssetState> uninstalled) { throw new UnsupportedOperationException(); }

    public File workspace() { throw new UnsupportedOperationException(); }

    public List<PackageAssetState> installed() { throw new UnsupportedOperationException(); }

    public List<PackageAssetState> uninstalled() { throw new UnsupportedOperationException(); }
}
