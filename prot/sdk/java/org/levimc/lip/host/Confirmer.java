// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

import java.util.List;

/** Asks the user (lip-sdk(3), "Host interfaces"). */
public interface Confirmer {
    /** A Confirmer without a user to ask, which says yes, as lip does without a terminal. */
    Confirmer YES = null;

    /**
     * Asks the user, once for all of {@code hooks}, whether to run their hook commands (prot/lip-workspace.7.scd,
     * "Confirming hook commands"); called before the operation changes anything. True lets them run.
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
