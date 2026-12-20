// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.util.List;

/** A package whose hook commands require confirmation (protocol/lip-workspace.7.scd, "Confirming hook commands"). */
public final class HookConfirmation {
    public HookConfirmation(String identity, String version, boolean uninstall, List<String> commands) { throw new UnsupportedOperationException(); }

    public String identity() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public boolean uninstall() { throw new UnsupportedOperationException(); }

    public List<String> commands() { throw new UnsupportedOperationException(); }
}
