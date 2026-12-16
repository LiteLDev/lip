// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.host;

import java.util.List;

/**
 * A package whose hook commands an operation asks the user to let run (prot/lip-workspace.7.scd, "Confirming hook
 * commands").
 */
public final class HookConfirmation {
    /** The package identity: its id, then '#' and the variant when that is not "". */
    public String identity() { throw new UnsupportedOperationException(); }

    /** The version that the operation installs or uninstalls. */
    public String version() { throw new UnsupportedOperationException(); }

    /** Whether the operation uninstalls the package (only its uninstall hooks run), else installs it. */
    public boolean uninstall() { throw new UnsupportedOperationException(); }

    /** The commands that would run, each prefixed with its hook name, such as {@code pre_install: ./setup.sh}. */
    public List<String> commands() { throw new UnsupportedOperationException(); }

    public HookConfirmation(String identity, String version, boolean uninstall, List<String> commands) { throw new UnsupportedOperationException(); }
}
