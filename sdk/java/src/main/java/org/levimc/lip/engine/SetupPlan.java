package org.levimc.lip.engine;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/**
 * Setup plan returned by {@link Engine#planSetup} (protocol/lip-sdk.3.scd, "Workspace setup"): {@link #packages()} are the
 * planned changes and {@link #leftOut()} are identities of incompatible kept packages that would be uninstalled.
 */
public final class SetupPlan {
    private final List<PlannedPackage> packages;
    private final List<String> leftOut;

    public SetupPlan(List<PlannedPackage> packages, List<String> leftOut) {
        this.packages = packages == null ? Collections.<PlannedPackage>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(packages));
        this.leftOut = leftOut == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(leftOut));
    }

    public List<PlannedPackage> packages() { return packages; }
    public List<String> leftOut() { return leftOut; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof SetupPlan)) return false;
        SetupPlan p = (SetupPlan) o;
        return packages.equals(p.packages) && leftOut.equals(p.leftOut);
    }

    @Override
    public int hashCode() {
        return Objects.hash(packages, leftOut);
    }
}
