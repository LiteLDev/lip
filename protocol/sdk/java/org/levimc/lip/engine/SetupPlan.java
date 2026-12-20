// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

import java.util.List;

/**
 * Setup plan returned by {@link Engine#planSetup} (protocol/lip-sdk.3.scd, "Workspace setup"): {@link #packages()} are the
 * planned changes and {@link #leftOut()} are identities of incompatible kept packages that would be uninstalled.
 */
public final class SetupPlan {
    public SetupPlan(List<PlannedPackage> packages, List<String> leftOut) { throw new UnsupportedOperationException(); }

    public List<PlannedPackage> packages() { throw new UnsupportedOperationException(); }

    public List<String> leftOut() { throw new UnsupportedOperationException(); }
}
