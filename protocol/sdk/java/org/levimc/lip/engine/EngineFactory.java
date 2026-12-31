// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.engine;

import java.io.File;

import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;

/** Operations of the module {@code engine}. */
public final class EngineFactory {
    private EngineFactory() { throw new UnsupportedOperationException(); }

    public static Engine open(File workspace, EngineOptions options, Host host) throws LipException { throw new UnsupportedOperationException(); }
}
