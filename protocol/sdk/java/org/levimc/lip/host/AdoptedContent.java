// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.io.File;
import java.util.List;
import java.util.Map;

/** One unowned content item returned by {@link AssetHandler#scanUnowned} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class AdoptedContent {
    public AdoptedContent(String id, String version, String name, String assetType, String label,
            byte[] manifest, File contentPath, String contentFileName, List<String> files,
            Map<String, String> assetData) { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String assetType() { throw new UnsupportedOperationException(); }

    public String label() { throw new UnsupportedOperationException(); }

    public byte[] manifest() { throw new UnsupportedOperationException(); }

    public File contentPath() { throw new UnsupportedOperationException(); }

    public String contentFileName() { throw new UnsupportedOperationException(); }

    public List<String> files() { throw new UnsupportedOperationException(); }

    public Map<String, String> assetData() { throw new UnsupportedOperationException(); }
}
