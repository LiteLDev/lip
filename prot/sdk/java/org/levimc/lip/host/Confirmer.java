// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/** Asks the user before running hooks or installing/changing the game (prot/lip-sdk.3.scd, "Host interfaces"). */
public interface Confirmer {
    /**
     * Ready-made confirmer for unattended hosts assuming yes (prot/lip-sdk.3.scd, "Unattended hosts"):
     * {@link #confirmHooks} returns {@code true} and {@link #confirmGame} returns {@code false}.
     */
    Confirmer UNATTENDED = null;

    boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) throws LipException;

    boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel) throws LipException;
}
