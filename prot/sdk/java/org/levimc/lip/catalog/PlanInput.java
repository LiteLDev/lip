// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import org.levimc.lip.versions.GameVersion;

/**
 * Input to {@link Catalog#decide} (prot/lip-catalog.7.scd, "Installing from the catalogue"): field {@code package} is
 * spelled {@link #pkg()} in Java.
 */
public final class PlanInput {
    public PlanInput(Variant variant, String version, GameVersion game, LoaderList loaders,
            InstallState loader, InstallState pkg, String loaderVersion) { throw new UnsupportedOperationException(); }

    public Variant variant() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public GameVersion game() { throw new UnsupportedOperationException(); }

    public LoaderList loaders() { throw new UnsupportedOperationException(); }

    public InstallState loader() { throw new UnsupportedOperationException(); }

    public InstallState pkg() { throw new UnsupportedOperationException(); }

    public String loaderVersion() { throw new UnsupportedOperationException(); }
}
