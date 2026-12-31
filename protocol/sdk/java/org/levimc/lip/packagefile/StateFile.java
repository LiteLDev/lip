// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.packagefile;

import java.util.List;

/** The state file {@code .lip/state.json} of a workspace. */
public final class StateFile {
    public StateFile(int format, String side, String platform, StateGame game, List<StatePackage> packages) { throw new UnsupportedOperationException(); }

    public int format() { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public StateGame game() { throw new UnsupportedOperationException(); }

    public List<StatePackage> packages() { throw new UnsupportedOperationException(); }
}
