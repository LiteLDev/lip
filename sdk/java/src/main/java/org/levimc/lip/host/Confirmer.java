package org.levimc.lip.host;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.versions.GameVersion;

/** Asks the user (lip-sdk(3), "Host interfaces"): whether to run hook commands, and whether to install the game. */
public interface Confirmer {
    /**
     * The confirmer of a host that can ask nobody (lip-sdk(3), "Unattended hosts"): it lets hook commands run, as a
     * host that assumes yes does, but installs no game, whose license only the user accepts (lip-setup(1), "The
     * license").
     */
    Confirmer UNATTENDED = new Confirmer() {
        @Override
        public boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel) {
            return true;
        }

        @Override
        public boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel) {
            return false;
        }
    };

    /**
     * Asks the user, once for all of {@code packages}, whether to run their hook commands (lip-workspace(7),
     * "Confirming hook commands"); called before the operation changes anything. True lets them run.
     */
    boolean confirmHooks(List<HookConfirmation> packages, Cancel cancel);

    /**
     * Asks the user whether the game {@code current} of the workspace (null when it has none) may be replaced by the
     * game {@code wanted}, installed or upgraded, before an install or update calls {@link GameProvider#install}.
     * False makes the operation fail with {@code ERR_PKG_GAME_VERSION_UNSUPPORTED}, changing nothing.
     */
    boolean confirmGame(GameVersion current, GameVersion wanted, Cancel cancel);
}
