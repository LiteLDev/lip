package org.levimc.lip.versions;

import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.VersionsInternal;

/** Operations of the module {@code versions} (protocol/lip-sdk.3.scd, "versions"). */
public final class Versions {
    private Versions() {
    }

    public static SemVer parse(String version) {
        SemVerCore v = SemVerCore.parse(version);
        if (v == null) return null;
        if (v.major.signum() < 0 || v.major.bitLength() >= 64
                || v.minor.signum() < 0 || v.minor.bitLength() >= 64
                || v.patch.signum() < 0 || v.patch.bitLength() >= 64) {
            return null;
        }
        return new SemVer(v.major.longValue(), v.minor.longValue(), v.patch.longValue(), v.prerelease, v.build);
    }

    public static int compare(String a, String b) {
        return VersionsInternal.compare(a, b);
    }

    public static boolean isPrerelease(String version) {
        return version != null && version.trim().contains("-");
    }

    public static boolean isStable(String version) {
        return !isPrerelease(version);
    }

    public static boolean satisfies(String version, String range) {
        SemVerCore v = SemVerCore.parse(version);
        SemVerCore.Range r = v == null ? null : SemVerCore.Range.parse(range);
        return r != null && r.matches(v);
    }

    public static GameVersion parseGame(String build) {
        return VersionsInternal.parseGame(build, false);
    }

    public static boolean gameSatisfies(GameVersion game, String range) {
        if (game == null || range == null) return false;
        if (satisfies(game.release(), range)) return true;
        return game.patch() != null && range.contains("-patch") && satisfies(game.patch(), range);
    }

    public static boolean gamesEqual(String a, String b) {
        return VersionsInternal.gamesEqual(a, b);
    }
}
