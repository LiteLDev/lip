// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.File;
import java.util.List;
import java.util.Map;

/** One unowned content item returned by {@link AssetHandler#scanUnowned}. */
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
