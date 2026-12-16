package org.levimc.lip.ids;

import org.levimc.lip.engine.Source;

/** Package ids (lip-package(7), "Package ids") and the ids that the SDK knows by name. */
public final class PackageId {
    /** The owner of the short keys and of the packages whose versions the catalogue lists (lip-sdk(3), "Version lists"). */
    public static final String LITELDEV_PREFIX = "github.com/LiteLDev/";
    /** The game, the canonical virtual dependency. */
    public static final String MINECRAFT = "github.com/LiteLDev/minecraft";
    /** The legacy alias of {@link #MINECRAFT}. */
    public static final String BDS = "github.com/LiteLDev/bds";
    /** LeviLamina, the loader. */
    public static final String LEVILAMINA = "github.com/LiteLDev/LeviLamina";

    private PackageId() {
    }

    /** Whether s is a package id: a valid Go module path (lip-package(7), "Package ids"). */
    public static boolean isValid(String s) {
        return s != null && Source.checkModulePath(s) == null;
    }

    /** Null when s is a package id, else an English reason. */
    public static String check(String s) {
        return s == null ? "no package id" : Source.checkModulePath(s);
    }

    /** Whether id (without a variant) is under {@link #LITELDEV_PREFIX}, compared ASCII case-insensitively. */
    public static boolean isLiteLDev(String id) {
        return id != null && id.regionMatches(true, 0, LITELDEV_PREFIX, 0, LITELDEV_PREFIX.length())
                && id.length() > LITELDEV_PREFIX.length();
    }

    /**
     * Whether id (without a variant) names the game: {@link #MINECRAFT} or {@link #BDS}, compared ASCII
     * case-insensitively.
     */
    public static boolean isGame(String id) {
        return equalsAscii(id, MINECRAFT) || equalsAscii(id, BDS);
    }

    /**
     * A key with a short name expanded: a key whose id (before '#') has no '/' becomes {@code github.com/LiteLDev/<key>},
     * its variant kept; {@code @modpack}, and any other key, is returned as it is.
     */
    public static String expandShort(String key) {
        if (key == null || key.isEmpty() || key.startsWith("@")) return key;
        int hash = key.indexOf('#');
        String id = hash < 0 ? key : key.substring(0, hash);
        return id.isEmpty() || id.indexOf('/') >= 0 ? key : LITELDEV_PREFIX + key;
    }

    static boolean equalsAscii(String a, String b) {
        if (a == null || b == null || a.length() != b.length()) return false;
        for (int i = 0; i < a.length(); i++) {
            char x = a.charAt(i), y = b.charAt(i);
            if (x >= 'A' && x <= 'Z') x += 32;
            if (y >= 'A' && y <= 'Z') y += 32;
            if (x != y) return false;
        }
        return true;
    }
}
