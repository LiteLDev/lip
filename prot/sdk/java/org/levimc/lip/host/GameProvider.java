// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

import java.io.File;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/**
 * The game of a workspace (prot/lip-sdk.3.scd, "Host interfaces"; prot/lip-package.7.scd, "The game"): what satisfies the virtual
 * dependency {@code github.com/LiteLDev/minecraft} (and its legacy alias {@code github.com/LiteLDev/bds}). Installing
 * the game depends on the platform, so the host does it: lip installs the server, a launcher the client. When an
 * install or update needs a game that the workspace does not have, the SDK asks the host first
 * ({@link Confirmer#confirmGame}) and, when it agrees, calls {@link #install} before its transaction. The SDK never
 * removes the game: uninstalling packages leaves the game, its files and its record as they are.
 */
public interface GameProvider {
    /**
     * The game installed in {@code workspace}, with its build hint ({@link GameVersion#buildHint()}); null when the
     * workspace has no game.
     */
    GameVersion installed(File workspace, Cancel cancel) throws LipException;

    /**
     * Installs the game {@code version} in {@code workspace}, or upgrades the one it has to it. {@code build} is the
     * build hint: "" for the client, "windows" or "linux" for the server. Progress and messages go to
     * {@code progress}. When {@code cancel} fires, it stops and fails with {@code ERR_PKG_TASK_CANCELLED}.
     */
    void install(File workspace, GameVersion version, String build, Reporter progress, Cancel cancel)
            throws LipException;
}
