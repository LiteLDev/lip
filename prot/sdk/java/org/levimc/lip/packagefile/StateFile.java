// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

import java.util.List;

/** The state file {@code .lip/state.json} of a workspace (prot/state.json.5.scd). */
public final class StateFile {
    public StateFile(int format, String side, String platform, StateGame game, List<StatePackage> packages) { throw new UnsupportedOperationException(); }

    public int format() { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public StateGame game() { throw new UnsupportedOperationException(); }

    public List<StatePackage> packages() { throw new UnsupportedOperationException(); }
}
