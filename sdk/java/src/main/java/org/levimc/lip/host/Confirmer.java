package org.levimc.lip.host;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/** Asks the user before running hooks or installing/changing the game (protocol/lip-sdk.3.scd, "Host interfaces"). */
public interface Confirmer {
    /**
     * Ready-made confirmer for unattended hosts assuming yes (protocol/lip-sdk.3.scd, "Unattended hosts"):
     * {@link #confirmHooks} returns {@code true} and {@link #confirmGame} returns {@code false}.
     */
    Confirmer UNATTENDED = new Confirmer() {
        @Override
        public boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) throws LipException {
            return true;
        }

        @Override
        public boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel) throws LipException {
            return false;
        }
    };

    boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) throws LipException;

    boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel) throws LipException;
}
