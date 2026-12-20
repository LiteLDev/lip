// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.io.File;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/** The game of a workspace (protocol/lip-sdk.3.scd, "Host interfaces"). The SDK never uninstalls the game. */
public interface GameProvider {
    GameVersion installed(File workspace, Cancel cancel) throws LipException;

    void install(File workspace, GameVersion version, String build, Reporter progress, Cancel cancel)
            throws LipException;
}
