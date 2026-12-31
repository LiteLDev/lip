// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.util.List;

/** Result returned by {@link AssetHandler#planInstall}. */
public final class AssetPlanResult {
    public AssetPlanResult(List<PlannedWrite> writes, String state) { throw new UnsupportedOperationException(); }

    public List<PlannedWrite> writes() { throw new UnsupportedOperationException(); }

    public String state() { throw new UnsupportedOperationException(); }
}
