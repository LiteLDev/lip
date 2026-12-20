// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

/** Options for install, update, uninstall and setup (protocol/lip-sdk.3.scd, "engine"). */
public final class OperationOptions {
    public OperationOptions(boolean dryRun, boolean ignoreScripts, boolean noDependencies) { throw new UnsupportedOperationException(); }

    public boolean dryRun() { throw new UnsupportedOperationException(); }

    public boolean ignoreScripts() { throw new UnsupportedOperationException(); }

    public boolean noDependencies() { throw new UnsupportedOperationException(); }
}
