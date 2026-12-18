// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modpack;

import java.io.File;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.versions.GameVersion;

/** Export plan returned by {@link Modpack#plan} (prot/lip-sdk.3.scd, "modpack"). */
public final class ModpackPlan {
    private ModpackPlan() { throw new UnsupportedOperationException(); }

    public List<ModpackItem> items() { throw new UnsupportedOperationException(); }

    public GameVersion game() { throw new UnsupportedOperationException(); }

    public String loader() { throw new UnsupportedOperationException(); }

    public byte[] manifest(List<String> excluded, ModpackMeta meta, String platform) throws LipException { throw new UnsupportedOperationException(); }

    public void write(File workspace, List<String> excluded, ModpackMeta meta, File output, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void write(File workspace, List<String> excluded, ModpackMeta meta, File output, Reporter reporter, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
