// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.engine;

import java.util.List;

/**
 * Confirming hook commands (prot/lip-workspace.7.scd, "Confirming hook commands"): the hooks hash of a package entry, and
 * what the user is asked to let run. The state file records the confirmed hash of a package as
 * {@code hooks_confirmed} (prot/state.json.5.scd).
 */
public final class Hooks {
    private Hooks() { throw new UnsupportedOperationException(); }

    /** A package whose hook commands need a confirmation, with the commands it would run. */
    public static final class Request {
        private Request() { throw new UnsupportedOperationException(); }

        /** The package identity (id, then '#' and the variant when not ""). */
        public final String identity;

        /** Whether the operation uninstalls the package (only its uninstall hooks run), else installs it. */
        public final boolean uninstall;

        public final List<String> preInstall;

        public final List<String> postInstall;

        public final List<String> preUninstall;

        public final List<String> postUninstall;

        /** The commands that the operation would run for this package, each prefixed with its hook name. */
        public List<String> commands() { throw new UnsupportedOperationException(); }
    }
}
