// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import java.util.List;

/**
 * The state file {@code .lip/state.json} of a workspace (prot/state.json.5.scd), and the names of the other files of
 * {@code .lip} (prot/lip-workspace.7.scd, prot/journal.5.scd). Immutable.
 * <p>
 * Writing the file back writes the members of the file and of its packages that prot/state.json.5.scd does not
 * describe, after the described ones, as they were read.
 */
public final class StateFile {
    private StateFile() { throw new UnsupportedOperationException(); }

    /** 4. */
    public int format() { throw new UnsupportedOperationException(); }

    /** "server" or "client". */
    public String side() { throw new UnsupportedOperationException(); }

    /** The platform of the environment. */
    public String platform() { throw new UnsupportedOperationException(); }

    /** The game of the workspace; null when the file records none. */
    public StateGame game() { throw new UnsupportedOperationException(); }

    /** The installed packages, in installation order. */
    public List<StatePackage> packages() { throw new UnsupportedOperationException(); }
}
