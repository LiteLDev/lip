// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;

/**
 * Install decision returned by {@link Catalog#decide} (prot/lip-catalog.7.scd, "Installing from the catalogue"):
 * {@link #action()} is "install", "upgrade", "downgrade", "mark" or "reinstall", and {@link #blocker()} is an
 * {@code ErrorCodes} constant or null.
 */
public final class InstallPlan {
    public InstallPlan(String version, boolean needsLoader, List<String> loaderChoices, String loaderVersion,
            boolean loaderDowngrade, String action, String blocker) { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public boolean needsLoader() { throw new UnsupportedOperationException(); }

    public List<String> loaderChoices() { throw new UnsupportedOperationException(); }

    public String loaderVersion() { throw new UnsupportedOperationException(); }

    public boolean loaderDowngrade() { throw new UnsupportedOperationException(); }

    public String action() { throw new UnsupportedOperationException(); }

    public String blocker() { throw new UnsupportedOperationException(); }
}
