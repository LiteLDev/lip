package org.levimc.lip.versions;

import org.levimc.lip.engine.SemVer;

import java.math.BigInteger;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.regex.Pattern;

/**
 * Versions: SemVer versions and ranges as lip reads them (lip-package(7), "Terms"), and game versions, one rule for the
 * server and the client (lip-sdk(3), "Game versions").
 */
public final class Versions {
    private static final BigInteger HUNDRED = BigInteger.valueOf(100);
    private static final BigInteger THOUSAND = BigInteger.valueOf(1000);
    private static final Pattern DIGITS = Pattern.compile("[0-9]+");
    private static final Comparator<String> TEXT_ORDER =
            String.CASE_INSENSITIVE_ORDER.thenComparing(Comparator.reverseOrder());

    private Versions() {
    }

    /**
     * The game versions of a build ({@link #parseGame(String, boolean)}), not named a preview; null when build is not
     * a build.
     */
    public static GameVersion parseGame(String build) {
        return parseGame(build, false);
    }

    /**
     * The game versions of a build: three or four decimal numbers separated by ".", optionally after one "v" or "V",
     * nothing else (no white space, no sign). Its release is a.b.c and, with a fourth number d, its patch a.b.c-patch.d,
     * the numbers without leading zeros; when c is 1000 or more, c / 100 (rounded down) and c % 100 stand for c and d,
     * whatever d is, so that such a build has a patch even of three numbers ("1.21.13001": 1.21.130 and
     * 1.21.130-patch.1). Null when build is not a build, or its release or patch is not a SemVer version (lip-package(7),
     * "Terms"), such as one longer than 1024 characters.
     */
    public static GameVersion parseGame(String build, boolean preview) {
        if (build == null) return null;
        String s = build;
        if (!s.isEmpty() && (s.charAt(0) == 'v' || s.charAt(0) == 'V')) s = s.substring(1);
        String[] parts = s.split("\\.", -1);
        if (parts.length != 3 && parts.length != 4) return null;
        BigInteger[] n = new BigInteger[parts.length];
        for (int i = 0; i < parts.length; i++) {
            if (!DIGITS.matcher(parts[i]).matches()) return null;
            n[i] = new BigInteger(parts[i]);
        }
        BigInteger c = n[2];
        BigInteger d = parts.length == 4 ? n[3] : null;
        if (c.compareTo(THOUSAND) >= 0) {
            BigInteger[] qr = c.divideAndRemainder(HUNDRED);
            c = qr[0];
            d = qr[1];
        }
        String release = n[0] + "." + n[1] + "." + c;
        String patch = d == null ? null : release + "-patch." + d;
        // A release or patch that is not a SemVer version, such as one over the 1024 characters of SemVer.parse, is
        // malformed like any other: its build is not a build.
        if (SemVer.parse(release) == null || (patch != null && SemVer.parse(patch) == null)) return null;
        return new GameVersion(build, release, patch, "", preview);
    }

    /**
     * The game versions that builds are builds of, from the highest to the lowest by SemVer precedence, each with the
     * first build in builds that has it as its release or its patch. A null element is skipped.
     */
    public static Map<String, GameVersion> byVersion(List<GameVersion> builds) {
        Map<String, GameVersion> first = new LinkedHashMap<>();
        if (builds != null) {
            for (GameVersion b : builds) {
                if (b == null) continue;
                first.putIfAbsent(b.release, b);
                if (b.patch != null) first.putIfAbsent(b.patch, b);
            }
        }
        List<String> names = new ArrayList<>(first.keySet());
        names.sort((a, b) -> SemVer.parse(b).compareTo(SemVer.parse(a)));
        Map<String, GameVersion> out = new LinkedHashMap<>();
        for (String name : names) out.put(name, first.get(name));
        return out;
    }

    /**
     * Whether a game ({@link #parseGame}) satisfies a range of a dependency on the game: its release does, or the
     * range contains "-patch" and its patch does. A string that is not a game, or a range that is not one, satisfies
     * nothing.
     */
    public static boolean gameSatisfies(String game, String range) {
        GameVersion g = parseGame(game);
        if (g == null || range == null) return false;
        if (satisfies(g.release, range)) return true;
        return g.patch != null && range.contains("-patch") && satisfies(g.patch, range);
    }

    /**
     * Whether two games are equal: as many numbers, each equal as a number, a leading "v" or "V" left out
     * ("1.21.132.1" equals "1.21.132.01", not "1.21.132"). A string that is not a game equals nothing.
     */
    public static boolean gamesEqual(String a, String b) {
        String[] x = gameNumbers(a), y = gameNumbers(b);
        if (x == null || y == null || x.length != y.length) return false;
        for (int i = 0; i < x.length; i++) if (!new BigInteger(x[i]).equals(new BigInteger(y[i]))) return false;
        return true;
    }

    private static String[] gameNumbers(String game) {
        return parseGame(game) == null ? null : (game.charAt(0) == 'v' || game.charAt(0) == 'V' ? game.substring(1) : game).split("\\.");
    }

    /** Whether s is a SemVer version (lip-package(7), "Terms"), build metadata allowed. */
    public static boolean isValid(String s) {
        return SemVer.parse(s) != null;
    }

    /** Whether s is a version range of lip (lip-package(7), "Terms"). */
    public static boolean isValidRange(String s) {
        return SemVer.Range.parse(s) != null;
    }

    /** Whether the SemVer version is in the range; false when either is not one. */
    public static boolean satisfies(String version, String range) {
        SemVer v = SemVer.parse(version);
        SemVer.Range r = v == null ? null : SemVer.Range.parse(range);
        return r != null && r.matches(v);
    }

    /** s trimmed, without one leading "v" or "V". */
    public static String normalizeSemverInput(String s) {
        s = s == null ? "" : s.trim();
        if (!s.isEmpty() && (s.charAt(0) == 'v' || s.charAt(0) == 'V')) s = s.substring(1);
        return s;
    }

    /**
     * Versions by SemVer precedence, a missing minor or patch read as 0 and a leading "v" left out, above any other
     * text, which compares case-insensitively; -1, 0 or 1.
     */
    public static int compare(String a, String b) {
        SemVer av = parseLoose(a), bv = parseLoose(b);
        if (av != null && bv != null) return Integer.signum(av.compareTo(bv));
        if (av != null || bv != null) return av != null ? 1 : -1;
        return Integer.signum(TEXT_ORDER.compare(normalizeSemverInput(a), normalizeSemverInput(b)));
    }

    /** Like {@link SemVer#parse} after {@link #normalizeSemverInput}, with a missing minor or patch read as 0. */
    static SemVer parseLoose(String v) {
        String s = normalizeSemverInput(v);
        String core = s.split("[-+]", 2)[0];
        String rest = s.substring(core.length());
        int dots = core.length() - core.replace(".", "").length();
        for (int i = dots; i < 2 && !core.isEmpty(); i++) core += ".0";
        return SemVer.parse(core + rest);
    }

    /** Dotted versions segment by segment, numerically where both segments are numbers, a missing one 0; -1, 0 or 1. */
    public static int compareVersions(String a, String b) {
        String[] as = (a == null ? "" : a).split("\\.", -1);
        String[] bs = (b == null ? "" : b).split("\\.", -1);
        int n = Math.max(as.length, bs.length);
        for (int i = 0; i < n; i++) {
            String ai = i < as.length ? as[i] : "0";
            String bi = i < bs.length ? bs[i] : "0";
            int c = DIGITS.matcher(ai).matches() && DIGITS.matcher(bi).matches()
                    ? new BigInteger(ai).compareTo(new BigInteger(bi)) : ai.equals(bi) ? 0 : TEXT_ORDER.compare(ai, bi);
            if (c != 0) return Integer.signum(c);
        }
        return 0;
    }

    /** A prerelease is a version with a "-" (a SemVer prerelease), as every LeviMC client reads it. */
    public static boolean isPrerelease(String v) {
        return v != null && v.trim().contains("-");
    }

    /** Whether v is a release: not a prerelease. */
    public static boolean isStable(String v) {
        return !isPrerelease(v);
    }
}
