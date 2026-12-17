package org.levimc.lip.catalog;

import java.util.Objects;

import org.levimc.lip.versions.GameVersion;

/** Game and optional loader version chosen by {@link Catalog#setupTarget}. */
public final class SetupTarget {
    private final GameVersion game;
    private final String loader;

    public SetupTarget(GameVersion game, String loader) {
        this.game = game;
        this.loader = loader;
    }

    public GameVersion game() { return game; }
    public String loader() { return loader; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof SetupTarget)) return false;
        SetupTarget s = (SetupTarget) o;
        return Objects.equals(game, s.game) && Objects.equals(loader, s.loader);
    }

    @Override
    public int hashCode() {
        return Objects.hash(game, loader);
    }
}
