// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

/** A build of the game. */
public final class GameVersion {
    public GameVersion(String build, String release, String patch, String buildHint, boolean preview) { throw new UnsupportedOperationException(); }

    public String build() { throw new UnsupportedOperationException(); }

    public String release() { throw new UnsupportedOperationException(); }

    public String patch() { throw new UnsupportedOperationException(); }

    public String buildHint() { throw new UnsupportedOperationException(); }

    public boolean preview() { throw new UnsupportedOperationException(); }

    /** Whether the game satisfies a game dependency range. */
    public boolean satisfies(String range) { throw new UnsupportedOperationException(); }
}
