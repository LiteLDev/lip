package org.levimc.lip.engine;

import java.util.Objects;

import org.levimc.lip.versions.GameVersion;

/** One planned package or game change (protocol/lip-sdk.3.scd, "engine"): {@link #action()} is "install", "uninstall", "replace" or "mark". */
public final class PlannedPackage {
    static final String INSTALL = "install";
    static final String UNINSTALL = "uninstall";
    static final String REPLACE = "replace";
    static final String MARK = "mark";

    private final String identity;
    private final String version;
    private final String action;
    private final boolean fromToothJson;
    private final GameVersion game;

    public PlannedPackage(String identity, String version, String action, boolean fromToothJson, GameVersion game) {
        this.identity = identity;
        this.version = version;
        this.action = action;
        this.fromToothJson = fromToothJson;
        this.game = game;
    }

    public String identity() { return identity; }
    public String version() { return version; }
    public String action() { return action; }
    public boolean fromToothJson() { return fromToothJson; }
    public GameVersion game() { return game; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof PlannedPackage)) return false;
        PlannedPackage p = (PlannedPackage) o;
        return fromToothJson == p.fromToothJson && Objects.equals(identity, p.identity)
                && Objects.equals(version, p.version) && Objects.equals(action, p.action)
                && Objects.equals(game, p.game);
    }

    @Override
    public int hashCode() {
        return Objects.hash(identity, version, action, fromToothJson, game);
    }

    @Override
    public String toString() {
        return action + " " + identity + " " + version;
    }
}
