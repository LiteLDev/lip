package org.levimc.lip.host;

import java.util.List;

/** Asks the user (lip-sdk(3), "Host interfaces"). */
public interface Confirmer {
    /** A Confirmer without a user to ask, which says yes, as lip does without a terminal. */
    Confirmer YES = new Confirmer() {
        @Override
        public boolean confirmHooks(List<HookConfirmation> hooks) {
            return true;
        }

        @Override
        public boolean confirmGame(String current, String wanted) {
            return true;
        }
    };

    /**
     * Asks the user, once for all of {@code hooks}, whether to run their hook commands (lip-workspace(7), "Confirming
     * hook commands"); called before the operation changes anything. True lets them run.
     */
    boolean confirmHooks(List<HookConfirmation> hooks);

    /**
     * Asks the user whether to install the game {@code wanted} (a version, as {@link GameProvider#install} takes it)
     * in the workspace, which has the game {@code current} (null: none), so that the packages of the operation can be
     * installed; called before the operation changes anything. False fails the operation with
     * {@code ERR_PKG_GAME_VERSION_UNSUPPORTED}, and nothing changes.
     */
    boolean confirmGame(String current, String wanted);
}
