package org.levimc.lip.engine;

import java.util.Locale;

/**
 * The game dependencies of lip (lip-package(7), "Dependency kinds"): {@code github.com/LiteLDev/minecraft[#v]}
 * ({@link ClientGame}), and {@code github.com/LiteLDev/bds[#v]}, its legacy alias, read as minecraft with the same
 * variant. They are virtual: they name no repository and nothing is downloaded; the game of the workspace satisfies
 * them when its version satisfies the range.
 */
public final class GameDependency {
    /** The legacy alias of {@link ClientGame#ID}, which writers no longer write. */
    public static final String BDS = "github.com/LiteLDev/bds";

    private GameDependency() {
    }

    /**
     * Whether a dependency key ("id" or "id#variant") is the alias bds of the game, with or without a variant. It is
     * virtual too: it is never fetched.
     */
    public static boolean isBds(String key) {
        if (key == null) return false;
        String k = key.trim();
        int hash = k.indexOf('#');
        return (hash < 0 ? k : k.substring(0, hash)).toLowerCase(Locale.ROOT).equals(BDS.toLowerCase(Locale.ROOT));
    }

    /** Whether a dependency key names the game, minecraft or bds ({@link ClientGame#isDependency}). */
    public static boolean isGame(String key) {
        return ClientGame.isDependency(key == null ? null : key.trim());
    }
}
