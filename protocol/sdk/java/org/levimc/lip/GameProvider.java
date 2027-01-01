// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

import java.io.File;

/** The game of a workspace. The SDK never uninstalls the game. */
public interface GameProvider {
    GameVersion installed(File workspace, Cancel cancel) throws LipException;

    void install(File workspace, GameVersion version, String build, Reporter progress, Cancel cancel)
            throws LipException;
}
