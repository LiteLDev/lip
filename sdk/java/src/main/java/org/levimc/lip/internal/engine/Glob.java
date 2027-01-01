package org.levimc.lip.internal.engine;

/** Globs of package files: {@link org.levimc.lip.internal.pkgfile.Glob}. */
final class Glob {
    private Glob() {
    }

    static boolean hasMeta(String s) {
        return org.levimc.lip.internal.pkgfile.Glob.hasMeta(s);
    }

    static String check(String glob) {
        return org.levimc.lip.internal.pkgfile.Glob.check(glob);
    }

    static boolean isValid(String glob) {
        return org.levimc.lip.internal.pkgfile.Glob.isValid(glob);
    }

    static boolean matches(String glob, String path) {
        return org.levimc.lip.internal.pkgfile.Glob.matches(glob, path);
    }
}
