package org.levimc.lip.engine;

import java.util.Locale;

/**
 * The kinds of dependency keys (lip-package(7), "Dependency kinds"): the fake dependency {@code @modpack}
 * ({@link Manifest#MODPACK_KEY}); short keys, expanded by {@link Source#expandBare}; the virtual dependencies
 * {@code github.com/LiteLDev/minecraft}, the game of the workspace, and {@code github.com/LiteLDev/bds}, its legacy
 * alias whose variant is a build hint; and normal ones. A virtual dependency is never resolved from a repository: the
 * game that the host's {@link org.levimc.lip.host.GameProvider} reports satisfies it.
 */
final class Virtual {
    /** The prefix of the ids whose version lists come from the catalogue only (lip-package(7), "Versions"). */
    static final String LITELDEV = "github.com/liteldev/";

    private Virtual() {
    }

    /** Whether a source names the game: minecraft or its alias bds, whatever its variant. */
    static boolean is(Source s) {
        return s.kind == Source.Kind.REPO && (ClientGame.is(s.location) || GameDependency.isBds(s.location));
    }

    /** The build hint of a virtual source: the variant of bds ("windows", "linux" or ""); "" for minecraft. */
    static String buildHint(Source s) {
        return GameDependency.isBds(s.location) ? s.variant : "";
    }

    /**
     * Null when a virtual {@code location} may have {@code variant}, else why not: minecraft has no variant, and bds
     * only "windows" and "linux"; null for a location that is not virtual.
     */
    static String checkVariant(String location, String variant) {
        if (variant.isEmpty()) return null;
        if (ClientGame.is(location)) return ClientGame.ID + " has no variant \"" + variant + "\"";
        if (GameDependency.isBds(location) && !variant.equals("windows") && !variant.equals("linux")) {
            return GameDependency.BDS + " has the variants \"windows\" and \"linux\" only, not \"" + variant + "\"";
        }
        return null;
    }

    /** Whether the version list of a repository comes from levimc.org: its id is below github.com/LiteLDev/. */
    static boolean isLiteLDev(String location) {
        return location.toLowerCase(Locale.ROOT).startsWith(LITELDEV);
    }

    /**
     * The versions that a game is (lip-package(7), "Game versions"): of a build ("1.21.132.1"), its release and patch
     * ({@link ClientGame#versions}); of a version ("1.21.132-patch.1" or "1.21.132", as a GameProvider reports it), its
     * release and itself. None when it is neither.
     */
    static java.util.List<String> versionsOf(String game) {
        java.util.List<String> v = ClientGame.versions(game);
        if (!v.isEmpty() || game == null) return v;
        SemVer s = SemVer.parse(game.trim());
        if (s == null) return v;
        String text = game.trim();
        int dash = text.indexOf('-');
        if (dash > 0 && text.startsWith("patch.", dash + 1)) return java.util.Arrays.asList(text.substring(0, dash), text);
        return java.util.Collections.singletonList(text);
    }

    /**
     * Whether the game {@code game} satisfies {@code range}: its release does, or the range contains "-patch" and its
     * patch does (lip-catalog(7), "Compatibility of the client").
     */
    static boolean satisfies(String game, String range) {
        SemVer.Range r = range == null ? null : SemVer.Range.parse(range.trim());
        java.util.List<String> v = versionsOf(game);
        if (r == null || v.isEmpty()) return false;
        if (r.matches(v.get(0))) return true;
        return v.size() > 1 && range.contains("-patch") && r.matches(v.get(1));
    }

    /** The version a game is named by when it is installed: its patch, else its release; null when it is none. */
    static String version(String game) {
        java.util.List<String> v = versionsOf(game);
        return v.isEmpty() ? null : v.get(v.size() - 1);
    }
}
