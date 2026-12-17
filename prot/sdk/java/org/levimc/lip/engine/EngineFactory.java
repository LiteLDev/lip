// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

import java.io.File;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;

/** Operations of the module {@code engine} (prot/lip-sdk.3.scd, "engine"). */
public final class EngineFactory {
    private EngineFactory() { throw new UnsupportedOperationException(); }

    public static Engine open(File workspace, EngineOptions options, Host host) throws LipException { throw new UnsupportedOperationException(); }

    public static LocalPackage readLocal(File path, String side, String platform, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}
