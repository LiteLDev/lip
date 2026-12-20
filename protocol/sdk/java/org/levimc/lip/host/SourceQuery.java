// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import org.levimc.lip.versions.GameVersion;

/** Remote source location and workspace environment passed to {@link SourceProvider} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class SourceQuery {
    public SourceQuery(String location, String variant, String side, String platform,
            GameVersion gameVersion) { throw new UnsupportedOperationException(); }

    public String location() { throw new UnsupportedOperationException(); }

    public String variant() { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public GameVersion gameVersion() { throw new UnsupportedOperationException(); }
}
