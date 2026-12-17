// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.versions.GameVersion;

/** Asks the user (prot/lip-sdk.3.scd, "Host interfaces"): whether to run hook commands, and whether to install the game. */
public interface Confirmer {
    /**
     * The confirmer of a host that can ask nobody (prot/lip-sdk.3.scd, "Unattended hosts"): it lets hook commands run, as a
     * host that assumes yes does, but installs no game, whose license only the user accepts (prot/lip-setup.1.scd, "The
     * license").
     */
    Confirmer UNATTENDED = null;

    /**
     * Asks the user, once for all of {@code packages}, whether to run their hook commands (prot/lip-workspace.7.scd,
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
