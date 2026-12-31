// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/** Asks the user before running hooks or installing/changing the game. */
public interface Confirmer {
    /**
     * Ready-made confirmer for unattended hosts assuming yes: {@link #confirmHooks} returns {@code true} and {@link
     * #confirmGame} returns {@code false}.
     */
    Confirmer UNATTENDED = null;

    boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) throws LipException;

    boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel) throws LipException;
}
