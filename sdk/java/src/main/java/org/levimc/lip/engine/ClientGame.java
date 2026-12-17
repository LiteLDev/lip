package org.levimc.lip.engine;

import java.math.BigInteger;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Locale;

/**
 * The game (lip-package(7), "Dependency kinds"): the source {@code github.com/LiteLDev/minecraft[#v]}, compared ASCII
 * case-insensitively, and its legacy alias {@code github.com/LiteLDev/bds[#v]}, read as minecraft with the same
 * variant, name the game of a workspace, {@code v} being "", "windows" or "linux" (the build of the server; the client
 * takes only ""). It is a virtual package: no archive is read for it and nothing is installed by the engine; the host
 * satisfies a dependency on it with the game of the workspace, whose version must satisfy the range. The versions of the game are written as the versions of the
 * server are: a build a.b.c.d is the versions a.b.c and a.b.c-patch.d.
 */
public final class ClientGame {
    /** The location of the client game. */
    public static final String ID = "github.com/LiteLDev/minecraft";

    private ClientGame() {
    }

    /** Whether {@code location} (a module path) names the client game. */
    public static boolean is(String location) {
        return location != null && location.trim().toLowerCase(Locale.ROOT).equals(ID.toLowerCase(Locale.ROOT));
    }

    /**
     * Whether the key of "deps" ({@code id} or {@code id#variant}) names the game, minecraft or its alias bds, whatever
     * its variant (one other than "", "windows" and "linux" makes the key invalid).
     */
    public static boolean isDependency(String key) {
        if (key == null) return false;
        int hash = key.indexOf('#');
        String location = hash < 0 ? key : key.substring(0, hash);
        return is(location) || GameDependency.isBds(location);
    }

    /** Whether the key of "deps" is the game dependency of the client: the game (minecraft or bds) without a variant. */
    public static boolean isGameDependency(String key) {
        return key != null && key.indexOf('#') < 0 && isDependency(key);
    }

    /** Whether {@code variant} is a variant of the game: "", "windows" or "linux". */
    public static boolean isGameVariant(String variant) {
        return variant != null && (variant.isEmpty() || variant.equals("windows") || variant.equals("linux"));
    }

    /**
     * The key of "deps" that names the game, written canonically: {@code github.com/LiteLDev/minecraft[#v]}, for
     * minecraft or bds with the same variant; null when the key does not name the game.
     */
    public static String canonicalDependency(String key) {
        if (!isDependency(key)) return null;
        int hash = key.indexOf('#');
        return ID + (hash < 0 ? "" : key.substring(hash));
    }

    /**
     * The versions of the client game that the game version {@code game} is (lip-catalog(7), "Compatibility of the
     * client"): its release a.b.c and, when it has one, its patch a.b.c-patch.d, the numbers without leading zeros
     * ("1.21.132.1": 1.21.132 and 1.21.132-patch.1; "1.21.132": 1.21.132). When c is 1000 or more, of a game of three
     * numbers or of four, c packs the patch: they are a.b.c' and a.b.c'-patch.d' with c' = c / 100 and d' = c % 100,
     * whatever the fourth number is ("1.21.13001.0" and "1.21.13001": 1.21.130 and 1.21.130-patch.1). None when it is
     * not three or four decimal numbers, optionally after a "v" or "V".
     */
    public static List<String> versions(String game) {
        String g = game == null ? "" : game.trim();
        if (!g.isEmpty() && (g.charAt(0) == 'v' || g.charAt(0) == 'V')) g = g.substring(1);
        String[] parts = g.split("\\.", -1);
        if (parts.length != 3 && parts.length != 4) return Collections.emptyList();
        BigInteger[] n = new BigInteger[parts.length];
        for (int i = 0; i < parts.length; i++) {
            if (!digits(parts[i])) return Collections.emptyList();
            n[i] = new BigInteger(parts[i]);
        }
        BigInteger c = n[2], d = n.length == 4 ? n[3] : null;
        BigInteger hundred = BigInteger.valueOf(100);
        if (c.compareTo(BigInteger.valueOf(1000)) >= 0) {
            d = c.mod(hundred);
            c = c.divide(hundred);
        }
        List<String> out = new ArrayList<>();
        String release = n[0] + "." + n[1] + "." + c;
        out.add(release);
        if (d != null) out.add(release + "-patch." + d);
        return out;
    }

    private static boolean digits(String s) {
        if (s.isEmpty()) return false;
        for (int i = 0; i < s.length(); i++) {
            if (s.charAt(i) < '0' || s.charAt(i) > '9') return false;
        }
        return true;
    }

    /**
     * Whether the game version {@code game} satisfies {@code range} (a lip version range): its release does, or the
     * range contains "-patch" and its patch does; its patch is compared with no other range (lip-catalog(7),
     * "Compatibility of the client"). False for a range lip rejects or a game that is no version.
     */
    public static boolean satisfies(String game, String range) {
        SemVer.Range r = range == null ? null : SemVer.Range.parse(range.trim());
        if (r == null) return false;
        List<String> v = versions(game);
        if (v.isEmpty()) return false;
        if (r.matches(v.get(0))) return true;
        return v.size() > 1 && range.contains("-patch") && r.matches(v.get(1));
    }
}
