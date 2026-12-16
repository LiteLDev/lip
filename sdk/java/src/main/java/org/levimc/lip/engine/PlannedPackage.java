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

    /** The identity: of the package, or of the game ({@code github.com/LiteLDev/minecraft}). */
    public final String identity;
    /** The version it is installed at, or that is uninstalled. */
    public final String version;
    /** One of {@link #INSTALL}, {@link #UNINSTALL}, {@link #REPLACE} and {@link #MARK}. */
    public final String action;
    /** Whether its package file is read from a tooth.json (lip-compatibility(7)). */
    public final boolean fromToothJson;
    /** For the game, the game installed or upgraded (null when its version is that of no build); null for a package. */
    public final GameVersion game;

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
