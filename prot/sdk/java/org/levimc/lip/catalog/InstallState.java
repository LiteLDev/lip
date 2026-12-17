// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

/** Installed state of a package or loader in a workspace (prot/lip-sdk.3.scd, "catalog"). */
public final class InstallState {
    public InstallState(boolean installed, boolean explicit, String version, String error) { throw new UnsupportedOperationException(); }

    public boolean installed() { throw new UnsupportedOperationException(); }

    public boolean explicit() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String error() { throw new UnsupportedOperationException(); }
}
