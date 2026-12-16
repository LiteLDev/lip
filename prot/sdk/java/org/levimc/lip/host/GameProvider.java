// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

import java.io.File;
import java.io.IOException;

import org.levimc.lip.engine.Cancel;

/**
 * The game of a workspace (lip-sdk(3), "Host interfaces"; prot/lip-package.7.scd, "Dependency kinds"): what satisfies
 * the virtual dependency {@code github.com/LiteLDev/minecraft} (and its legacy alias {@code github.com/LiteLDev/bds}).
 * Installing the game depends on the platform, so the host does it: lip installs the server (BDS), a launcher the
 * client. When an install or update needs a game that the workspace does not have, the SDK asks the host first
 * ({@link Confirmer#confirmGame}) and, when it agrees, calls {@link #install} before its transaction. The SDK never
 * removes the game: uninstalling packages leaves the game, its files and its record as they are.
 */
public interface GameProvider {
    /**
     * The version of the game installed in {@code workspace}, as prot/lip-package.7.scd, "Game versions" names it
     * (such as {@code 1.21.130} or {@code 1.21.130-patch.1}); null when the workspace has no game.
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
