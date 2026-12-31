// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.versions;

/** Operations of the module {@code versions}. */
public final class Versions {
    private Versions() { throw new UnsupportedOperationException(); }

    public static SemVer parse(String version) { throw new UnsupportedOperationException(); }

    public static int compare(String a, String b) { throw new UnsupportedOperationException(); }

    public static boolean isPrerelease(String version) { throw new UnsupportedOperationException(); }

    public static boolean isStable(String version) { throw new UnsupportedOperationException(); }

    public static boolean satisfies(String version, String range) { throw new UnsupportedOperationException(); }

    public static GameVersion parseGame(String build) { throw new UnsupportedOperationException(); }

    public static boolean gameSatisfies(GameVersion game, String range) { throw new UnsupportedOperationException(); }

    public static boolean gamesEqual(String a, String b) { throw new UnsupportedOperationException(); }
}
