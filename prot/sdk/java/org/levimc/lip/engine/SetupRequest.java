// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

import java.util.List;

/**
 * Request for {@link Engine#planSetup} and {@link Engine#setup} (prot/lip-setup.1.scd; prot/lip-sdk.3.scd,
 * "Workspace setup"): {@link #build()} is "", "windows" or "linux".
 */
public final class SetupRequest {
    public SetupRequest(String game, String build, boolean loader, String loaderVersion, List<String> extraRequests) { throw new UnsupportedOperationException(); }

    public String game() { throw new UnsupportedOperationException(); }

    public String build() { throw new UnsupportedOperationException(); }

    public boolean loader() { throw new UnsupportedOperationException(); }

    public String loaderVersion() { throw new UnsupportedOperationException(); }

    public List<String> extraRequests() { throw new UnsupportedOperationException(); }
}
