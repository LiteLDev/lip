// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

import java.util.List;

/** Result returned by {@link AssetHandler#planInstall} (prot/lip-sdk.3.scd, "Host interfaces"). */
public final class AssetPlanResult {
    public AssetPlanResult(List<PlannedWrite> writes, String state) { throw new UnsupportedOperationException(); }

    public List<PlannedWrite> writes() { throw new UnsupportedOperationException(); }

    public String state() { throw new UnsupportedOperationException(); }
}
