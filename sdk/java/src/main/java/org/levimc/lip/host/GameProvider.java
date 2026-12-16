package org.levimc.lip.host;

import java.io.File;
import java.io.IOException;

import org.levimc.lip.engine.Cancel;

/**
 * The game of a workspace (lip-sdk(3), "Host interfaces"; lip-package(7), "Dependency kinds"): what satisfies the
 * virtual dependency {@code github.com/LiteLDev/minecraft} (and its legacy alias {@code github.com/LiteLDev/bds}).
 * Installing the game depends on the platform, so the host does it: lip installs the server (BDS), a launcher the
 * client. When an install or update needs a game that the workspace does not have, the SDK asks the host first
 * ({@link Confirmer#confirmGame}) and, when it agrees, calls {@link #install} before its transaction. The SDK never
 * removes the game: uninstalling packages leaves the game, its files and its record as they are.
 */
public interface GameProvider {
    /**
     * The version of the game installed in {@code workspace}, as lip-package(7), "Game versions" names it (such as
     * {@code 1.21.130} or {@code 1.21.130-patch.1}); null when the workspace has no game.
     */
    String installed(File workspace) throws IOException;

    /**
     * Installs the game of the version {@code version} in {@code workspace}, replacing the one it has.
     * {@code buildHint} is the build that the dependency asks for, the variant of {@code minecraft[#v]}:
     * {@code windows}, {@code linux} or "" for the one of the platform (a client takes only "").
     * Progress goes to {@code progress} (which may be null); when {@code cancel} fires, it stops with
     * InterruptedIOException.
     */
    void install(File workspace, String version, String buildHint, Reporter progress, Cancel cancel) throws IOException;
}
