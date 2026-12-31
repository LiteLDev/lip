// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.io.File;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/** The game of a workspace. The SDK never uninstalls the game. */
public interface GameProvider {
    GameVersion installed(File workspace, Cancel cancel) throws LipException;

    void install(File workspace, GameVersion version, String build, Reporter progress, Cancel cancel)
            throws LipException;
}
