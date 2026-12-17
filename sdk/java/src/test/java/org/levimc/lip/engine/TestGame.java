package org.levimc.lip.engine;

import java.io.File;
import java.util.List;
import java.util.concurrent.CopyOnWriteArrayList;

import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.Cancel;
import org.levimc.lip.host.GameProvider;
import org.levimc.lip.host.Reporter;

/** A GameProvider of tests: the workspace has the game {@link #game}; installing one records it and makes it the game. */
public final class TestGame implements GameProvider {
    public volatile String game;
    /** Whether {@link #install} fails (a host that cannot install that game). */
    public final boolean fixed;
    /** The build that {@link #install} installs (null: the version asked for). */
    public volatile String installs;
    /** "installed" and "install <version> <hint>", in order. */
    public final List<String> calls = new CopyOnWriteArrayList<>();

    private TestGame(String game, boolean fixed) {
        this.game = game;
        this.fixed = fixed;
    }

    /** A game of {@code version} that the host cannot change. */
    public static TestGame fixed(String version) {
        return new TestGame(version, true);
    }

    /** A game of {@code version} (null: none) that the host installs as asked. */
    public static TestGame installable(String version) {
        return new TestGame(version, false);
    }

    /** {@code engine} with the game {@code version}, or without a host game when it is null. */
    public static Engine on(Engine engine, String version) {
        return version == null ? engine : engine.gameProvider(fixed(version));
    }

    @Override
    public GameVersion installed(File workspace, Cancel cancel) {
        calls.add("installed");
        return Engine.gameOfVersion(game);
    }

    @Override
    public void install(File workspace, GameVersion wanted, String buildHint, Reporter progress, Cancel cancel)
            throws LipException {
        String version = Engine.gameVersionString(wanted);
        calls.add("install " + version + " " + buildHint);
        if (fixed) throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, "this test cannot install the game " + version);
        game = installs != null ? installs : version;
    }
}
