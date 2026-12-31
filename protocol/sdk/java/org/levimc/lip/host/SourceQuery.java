// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import org.levimc.lip.versions.GameVersion;

/** Remote source location and workspace environment passed to {@link SourceProvider}. */
public final class SourceQuery {
    public SourceQuery(String location, String variant, String side, String platform,
            GameVersion gameVersion) { throw new UnsupportedOperationException(); }

    public String location() { throw new UnsupportedOperationException(); }

    public String variant() { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public GameVersion gameVersion() { throw new UnsupportedOperationException(); }
}
