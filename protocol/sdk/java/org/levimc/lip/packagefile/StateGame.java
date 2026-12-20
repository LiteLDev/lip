// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

/** The game recorded in a state file (protocol/state.json.5.scd): {@link #buildHint()} is "", "windows" or "linux". */
public final class StateGame {
    public StateGame(String build, String buildHint) { throw new UnsupportedOperationException(); }

    public String build() { throw new UnsupportedOperationException(); }

    public String buildHint() { throw new UnsupportedOperationException(); }
}
