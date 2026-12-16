package org.levimc.lip.host;

import java.util.List;

/** Asks the user (lip-sdk(3), "Host interfaces"). */
public interface Confirmer {
    /** A Confirmer without a user to ask, which says yes, as lip does without a terminal. */
    Confirmer YES = hooks -> true;

    /**
     * Asks the user, once for all of {@code hooks}, whether to run their hook commands (lip-workspace(7), "Confirming
     * hook commands"); called before the operation changes anything. True lets them run.
     */
    boolean confirmHooks(List<HookConfirmation> hooks);
}
