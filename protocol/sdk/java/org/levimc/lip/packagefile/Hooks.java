// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

import java.util.List;

/** Hook commands of an entry (protocol/lip.toml.5.scd, "Keys"). */
public final class Hooks {
    public Hooks(List<String> preInstall, List<String> postInstall,
            List<String> preUninstall, List<String> postUninstall) { throw new UnsupportedOperationException(); }

    public List<String> preInstall() { throw new UnsupportedOperationException(); }

    public List<String> postInstall() { throw new UnsupportedOperationException(); }

    public List<String> preUninstall() { throw new UnsupportedOperationException(); }

    public List<String> postUninstall() { throw new UnsupportedOperationException(); }
}
