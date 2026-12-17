package org.levimc.lip.engine;

/** Globs of package files: {@link org.levimc.lip.packagefile.Glob}. */
final class Glob {
    private Glob() {
    }

    static boolean hasMeta(String s) {
        return org.levimc.lip.packagefile.Glob.hasMeta(s);
    }

    static String check(String glob) {
        return org.levimc.lip.packagefile.Glob.check(glob);
    }

    static boolean isValid(String glob) {
        return org.levimc.lip.packagefile.Glob.isValid(glob);
    }

    static boolean matches(String glob, String path) {
        return org.levimc.lip.packagefile.Glob.matches(glob, path);
    }
}
