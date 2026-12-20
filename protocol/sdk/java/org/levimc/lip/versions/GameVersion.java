// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.versions;

/** A build of the game (protocol/lip-sdk.3.scd, "Game versions"; protocol/lip-package.7.scd, "Game versions"). */
public final class GameVersion {
    public GameVersion(String build, String release, String patch, String buildHint, boolean preview) { throw new UnsupportedOperationException(); }

    public String build() { throw new UnsupportedOperationException(); }

    public String release() { throw new UnsupportedOperationException(); }

    public String patch() { throw new UnsupportedOperationException(); }

    public String buildHint() { throw new UnsupportedOperationException(); }

    public boolean preview() { throw new UnsupportedOperationException(); }
}
