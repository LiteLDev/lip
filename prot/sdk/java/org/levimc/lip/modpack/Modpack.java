// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modpack;

import java.io.File;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.packagefile.StateFile;
import org.levimc.lip.versions.GameVersion;

/** Operations of the module {@code modpack} (prot/lip-sdk.3.scd, "modpack"; prot/lip-pkg.1.scd, "lip pkg export"). */
public final class Modpack {
    private Modpack() { throw new UnsupportedOperationException(); }

    public static ModpackPlan plan(File workspace, StateFile state, GameVersion game, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static ModpackPlan plan(File workspace, StateFile state, GameVersion game, PlanOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
