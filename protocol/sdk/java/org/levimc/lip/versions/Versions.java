// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.versions;

/** Operations of the module {@code versions} (protocol/lip-sdk.3.scd, "versions"). */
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
