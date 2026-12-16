package org.levimc.lip.host;

import java.util.List;

/** Asks the user (lip-sdk(3), "Host interfaces"): whether to run hook commands, and whether to install the game. */
public interface Confirmer {
    /**
     * A Confirmer without a user to ask: it lets hook commands run, as lip does without a terminal, but installs no
     * game, whose license only the user accepts (lip-setup(1), "The license").
     */
    Confirmer UNATTENDED = new Confirmer() {
        @Override
        public boolean confirmHooks(List<HookConfirmation> hooks) {
            return true;
        }

        @Override
        public boolean confirmGame(String current, String wanted) {
            return false;
        }
    };

    /**
     * Asks the user, once for all of {@code hooks}, whether to run their hook commands (lip-workspace(7), "Confirming
     * hook commands"); called before the operation changes anything. True lets them run.
     */
    boolean confirmHooks(List<HookConfirmation> hooks);

    /**
     * Asks the user whether to install the game of the version {@code wanted} in the workspace, or to upgrade it from
     * {@code current} (null when the workspace has no game), before an install or update calls
     * {@link GameProvider#install}. False makes the operation fail with {@code ERR_PKG_GAME_VERSION_UNSUPPORTED},
     * changing nothing.
     */
    boolean confirmGame(String current, String wanted);
}
