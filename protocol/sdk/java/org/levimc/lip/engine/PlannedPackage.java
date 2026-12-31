// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.engine;

import org.levimc.lip.versions.GameVersion;

/** One planned package or game change: {@link #action()} is "install", "uninstall", "replace" or "mark". */
public final class PlannedPackage {
    public PlannedPackage(String identity, String version, String action, boolean fromToothJson, GameVersion game) { throw new UnsupportedOperationException(); }

    public String identity() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public String action() { throw new UnsupportedOperationException(); }

    public boolean fromToothJson() { throw new UnsupportedOperationException(); }

    public GameVersion game() { throw new UnsupportedOperationException(); }
}
