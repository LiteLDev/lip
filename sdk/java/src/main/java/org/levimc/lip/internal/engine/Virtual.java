package org.levimc.lip.internal.engine;

import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.SourceChecks;

/**
 * The kinds of dependency keys (lip-package(7), "Dependency kinds"): fake ones, which start with "@" ({@code @modpack},
 * {@code @library}; any other is ignored); short keys, expanded by {@link Source#expandBare}; the virtual dependency
 * {@code github.com/LiteLDev/minecraft[#v]}, the game of the workspace, and its legacy alias
 * {@code github.com/LiteLDev/bds[#v]}, read as minecraft with the same variant; and normal ones, resolved from git
 * version tags. The variant of the game is the build of the server ({@code windows} or {@code linux}); the client takes
 * only "". A virtual dependency is never resolved from a repository: the game that the host's
 * {@link org.levimc.lip.GameProvider} reports satisfies it.
 */
final class Virtual {
    private Virtual() {
    }

    /** Whether a source names the game: minecraft or its alias bds, whatever its variant. */
    static boolean is(Source s) {
        return s.kind == Source.Kind.REPO && SourceChecks.isGame(s.location);
    }

    /** The build hint of a virtual source: its variant ("windows", "linux" or ""). */
    static String buildHint(Source s) {
        return s.variant;
    }

    /** A dependency key ("id" or "id#variant") with the alias bds written as minecraft; any other as it is. */
    static String canonical(String key) {
        String game = SourceChecks.canonicalGameDependency(key);
        return game != null ? game : key;
    }

    /**
     * Null when a virtual {@code location} may have {@code variant}, else why not: minecraft and bds have the variants
     * "windows" and "linux" only; null for a location that is not virtual.
     */
    static String checkVariant(String location, String variant) {
        if (variant.isEmpty() || !SourceChecks.isGame(location)) return null;
        if (!SourceChecks.isGameVariant(variant)) {
            return location + " has the variants \"windows\" and \"linux\" only, not \"" + variant + "\"";
        }
        return null;
    }

    /**
     * The versions that a game is (lip-package(7), "Game versions"): of a build ("1.21.132.1"), its release and patch
     * ({@link ClientGame#versions}); of a version ("1.21.132-patch.1" or "1.21.132", as a GameProvider reports it), its
     * release and itself. None when it is neither.
     */
    static java.util.List<String> versionsOf(String game) {
        java.util.List<String> v = SourceChecks.clientGameVersions(game);
        if (!v.isEmpty() || game == null) return v;
        SemVerCore s = SemVerCore.parse(game.trim());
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
        SemVerCore.Range r = range == null ? null : SemVerCore.Range.parse(range.trim());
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

    /**
     * The build that a version of the game names, as the state file records it: a build as it is, a patch
     * ("1.21.132-patch.1") as its release and patch number ("1.21.132.1"), a release as it is; null when none.
     */
    static String build(String version) {
        if (version == null) return null;
        String v = version.trim();
        int dash = v.indexOf("-patch.");
        if (dash > 0) v = v.substring(0, dash) + "." + v.substring(dash + "-patch.".length());
        return StateFile.Game.isBuild(v) ? v : null;
    }
}
