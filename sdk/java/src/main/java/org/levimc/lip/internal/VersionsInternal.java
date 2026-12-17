package org.levimc.lip.internal;

import java.math.BigInteger;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.regex.Pattern;

import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

/** Internal version and game-version utilities shared across SDK packages. */
public final class VersionsInternal {
    private static final BigInteger HUNDRED = BigInteger.valueOf(100);
    private static final BigInteger THOUSAND = BigInteger.valueOf(1000);
    private static final Pattern DIGITS = Pattern.compile("[0-9]+");
    private static final Comparator<String> TEXT_ORDER =
            String.CASE_INSENSITIVE_ORDER.thenComparing(Comparator.reverseOrder());

    private VersionsInternal() {
    }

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
        if (SemVerCore.parse(release) == null || (patch != null && SemVerCore.parse(patch) == null)) return null;
        return new GameVersion(build, release, patch, "", preview);
    }

    public static GameVersion withBuildHint(GameVersion g, String buildHint) {
        if (g == null) return null;
        String h = buildHint == null ? "" : buildHint;
        return h.equals(g.buildHint()) ? g : new GameVersion(g.build(), g.release(), g.patch(), h, g.preview());
    }

    public static GameVersion withPreview(GameVersion g, boolean preview) {
        if (g == null) return null;
        return preview == g.preview() ? g : new GameVersion(g.build(), g.release(), g.patch(), g.buildHint(), preview);
    }

    public static Map<String, GameVersion> byVersion(List<GameVersion> builds) {
        Map<String, GameVersion> first = new LinkedHashMap<>();
        if (builds != null) {
            for (GameVersion b : builds) {
                if (b == null) continue;
                first.putIfAbsent(b.release(), b);
                if (b.patch() != null) first.putIfAbsent(b.patch(), b);
            }
        }
        List<String> names = new ArrayList<>(first.keySet());
        names.sort((a, b) -> SemVerCore.parse(b).compareTo(SemVerCore.parse(a)));
        Map<String, GameVersion> out = new LinkedHashMap<>();
        for (String name : names) out.put(name, first.get(name));
        return out;
    }

    public static boolean gameSatisfies(String game, String range) {
        return Versions.gameSatisfies(Versions.parseGame(game), range);
    }

    public static boolean gamesEqual(String a, String b) {
        String[] x = gameNumbers(a), y = gameNumbers(b);
        if (x == null || y == null || x.length != y.length) return false;
        for (int i = 0; i < x.length; i++) if (!new BigInteger(x[i]).equals(new BigInteger(y[i]))) return false;
        return true;
    }

    private static String[] gameNumbers(String game) {
        return Versions.parseGame(game) == null ? null
                : (game.charAt(0) == 'v' || game.charAt(0) == 'V' ? game.substring(1) : game).split("\\.");
    }

    public static boolean isValid(String s) {
        return SemVerCore.parse(s) != null;
    }

    public static boolean isValidRange(String s) {
        return SemVerCore.Range.parse(s) != null;
    }

    public static String normalizeSemverInput(String s) {
        s = s == null ? "" : s.trim();
        if (!s.isEmpty() && (s.charAt(0) == 'v' || s.charAt(0) == 'V')) s = s.substring(1);
        return s;
    }

    public static int compare(String a, String b) {
        SemVerCore av = parseLoose(a), bv = parseLoose(b);
        if (av != null && bv != null) return Integer.signum(av.compareTo(bv));
        if (av != null || bv != null) return av != null ? 1 : -1;
        return Integer.signum(TEXT_ORDER.compare(normalizeSemverInput(a), normalizeSemverInput(b)));
    }

    public static SemVerCore parseLoose(String v) {
        String s = normalizeSemverInput(v);
        String core = s.split("[-+]", 2)[0];
        String rest = s.substring(core.length());
        int dots = core.length() - core.replace(".", "").length();
        for (int i = dots; i < 2 && !core.isEmpty(); i++) core += ".0";
        return SemVerCore.parse(core + rest);
    }

    public static int compareVersions(String a, String b) {
        String[] as = (a == null ? "" : a).split("\\.", -1);
        String[] bs = (b == null ? "" : b).split("\\.", -1);
        int n = Math.max(as.length, bs.length);
        for (int i = 0; i < n; i++) {
            String ai = i < as.length ? as[i] : "0";
            String bi = i < bs.length ? bs[i] : "0";
            int c = DIGITS.matcher(ai).matches() && DIGITS.matcher(bi).matches()
                    ? new BigInteger(ai).compareTo(new BigInteger(bi))
                    : ai.equals(bi) ? 0 : TEXT_ORDER.compare(ai, bi);
            if (c != 0) return Integer.signum(c);
        }
        return 0;
    }
}
