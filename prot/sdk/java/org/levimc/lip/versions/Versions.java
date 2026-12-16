// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.versions;

import java.util.List;
import java.util.Map;

/**
 * Versions: SemVer versions and ranges as lip reads them (prot/lip-package.7.scd, "Terms"), and game versions, one rule
 * for the server and the client (prot/lip-sdk.3.scd, "Game versions").
 */
public final class Versions {
    private Versions() { throw new UnsupportedOperationException(); }

    /** {@link #parseGame(String, boolean)}, not named a preview; null when build is not a build. */
    public static GameVersion parseGame(String build) { throw new UnsupportedOperationException(); }

    /**
     * The game versions of a build: three or four decimal numbers separated by ".", optionally after one "v" or "V",
     * nothing else. Its release is a.b.c and, with a fourth number d, its patch a.b.c-patch.d, the numbers without
     * leading zeros; when c is 1000 or more, c / 100 (rounded down) and c % 100 stand for c and d, whatever d is, so
     * that such a build has a patch even of three numbers. Null when build is not a build, or its release or patch is
     * not a SemVer version, such as one longer than 1024 characters.
     */
    public static GameVersion parseGame(String build, boolean preview) { throw new UnsupportedOperationException(); }

    /**
     * The game versions that builds are builds of, from the highest to the lowest by SemVer precedence, each with the
     * first build in builds that has it as its release or its patch.
     */
    public static Map<String, GameVersion> byVersion(List<GameVersion> builds) { throw new UnsupportedOperationException(); }

    /**
     * Whether a game satisfies a range of a dependency on the game: its release does, or the range contains "-patch"
     * and its patch does. A string that is not a game, or a range that is not one, satisfies nothing.
     */
    public static boolean gameSatisfies(String game, String range) { throw new UnsupportedOperationException(); }

    /** Whether two games are equal: as many numbers, each equal as a number, a leading "v" or "V" left out. */
    public static boolean gamesEqual(String a, String b) { throw new UnsupportedOperationException(); }

    /** Whether s is a SemVer version, build metadata allowed. */
    public static boolean isValid(String s) { throw new UnsupportedOperationException(); }

    /** Whether s is a version range of lip. */
    public static boolean isValidRange(String s) { throw new UnsupportedOperationException(); }

    /** Whether the SemVer version is in the range; false when either is not one. */
    public static boolean satisfies(String version, String range) { throw new UnsupportedOperationException(); }

    /** s trimmed, without one leading "v" or "V". */
    public static String normalizeSemverInput(String s) { throw new UnsupportedOperationException(); }

    /**
     * Versions by SemVer precedence, a missing minor or patch read as 0 and a leading "v" left out, above any other
     * text, which compares case-insensitively; -1, 0 or 1.
     */
    public static int compare(String a, String b) { throw new UnsupportedOperationException(); }

    /** Dotted versions segment by segment, numerically where both segments are numbers, a missing one 0; -1, 0 or 1. */
    public static int compareVersions(String a, String b) { throw new UnsupportedOperationException(); }

    /** A prerelease is a version with a "-" (a SemVer prerelease), as every LeviMC client reads it. */
    public static boolean isPrerelease(String v) { throw new UnsupportedOperationException(); }

    /** Whether v is a release: not a prerelease. */
    public static boolean isStable(String v) { throw new UnsupportedOperationException(); }
}
