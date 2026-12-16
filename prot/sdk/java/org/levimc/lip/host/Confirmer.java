// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

import java.util.List;

/** Asks the user (lip-sdk(3), "Host interfaces"): whether to run hook commands, and whether to install the game. */
public interface Confirmer {
    /**
     * A Confirmer without a user to ask: it lets hook commands run, as lip does without a terminal, but installs no
     * game, whose license only the user accepts (lip-setup(1), "The license").
     */
    Confirmer UNATTENDED = null;

    /**
     * Asks the user, once for all of {@code hooks}, whether to run their hook commands (prot/lip-workspace.7.scd,
     * "Confirming hook commands"); called before the operation changes anything. True lets them run.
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
