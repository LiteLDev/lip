package org.levimc.lip.engine;

import org.levimc.lip.versions.GameVersion;

/** One change of an operation (lip-sdk(3), {@code PlannedPackage}). */
public final class PlannedPackage {
    /** The package is installed; it was not before. */
    public static final String INSTALL = "install";
    /** The package is uninstalled. */
    public static final String UNINSTALL = "uninstall";
    /**
     * The installed package is installed again: another version, commit or source of the same identity, or its
     * content restored from its local source.
     */
    public static final String REPLACE = "replace";
    /** Only whether the package is explicitly installed changes. */
    public static final String MARK = "mark";

    private final String identity;

    /** The identity: of the package, or of the game ({@code github.com/LiteLDev/minecraft}). */
    public String identity() {
        return identity;
    }

    private final String version;

    /** The version it is installed at, or that is uninstalled. */
    public String version() {
        return version;
    }

    private final String action;

    /** One of {@link #INSTALL}, {@link #UNINSTALL}, {@link #REPLACE} and {@link #MARK}. */
    public String action() {
        return action;
    }

    private final boolean fromToothJson;

    /** Whether its package file is read from a tooth.json (lip-compatibility(7)). */
    public boolean fromToothJson() {
        return fromToothJson;
    }

    private final GameVersion game;

    /** For the game, the game installed or upgraded (null when its version is that of no build); null for a package. */
    public GameVersion game() {
        return game;
    }

    PlannedPackage(String identity, String version, String action, boolean fromToothJson, GameVersion game) {
        this.identity = identity;
        this.version = version;
        this.action = action;
        this.fromToothJson = fromToothJson;
        this.game = game;
    }

    @Override
    public String toString() {
        return action + " " + identity + " " + version;
    }
}
