// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.engine;

import java.util.List;

/**
 * Setup plan returned by {@link Engine#planSetup}: {@link #packages()} are the planned changes and {@link #leftOut()}
 * are identities of incompatible kept packages that would be uninstalled.
 */
public final class SetupPlan {
    public SetupPlan(List<PlannedPackage> packages, List<String> leftOut) { throw new UnsupportedOperationException(); }

    public List<PlannedPackage> packages() { throw new UnsupportedOperationException(); }

    public List<String> leftOut() { throw new UnsupportedOperationException(); }
}
