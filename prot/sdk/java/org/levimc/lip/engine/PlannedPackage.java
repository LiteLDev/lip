// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

import org.levimc.lip.versions.GameVersion;

/** One planned package or game change (prot/lip-sdk.3.scd, "engine"): {@link #action()} is "install", "uninstall", "replace" or "mark". */
public final class PlannedPackage {
    public PlannedPackage(String identity, String version, String action, boolean fromToothJson, GameVersion game) { throw new UnsupportedOperationException(); }

    public String identity() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String action() { throw new UnsupportedOperationException(); }

    public boolean fromToothJson() { throw new UnsupportedOperationException(); }

    public GameVersion game() { throw new UnsupportedOperationException(); }
}
