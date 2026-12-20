// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.io.File;

/** Request passed to {@link AssetHandler#planInstall} during early validation (protocol/lip-sdk.3.scd, "Host interfaces"). */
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
