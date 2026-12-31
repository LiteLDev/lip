// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.engine;

import java.util.List;

/** Request for {@link Engine#planSetup} and {@link Engine#setup}: {@link #build()} is "", "windows" or "linux". */
public final class SetupRequest {
    public SetupRequest(String game, String build, boolean loader, String loaderVersion, List<String> extraRequests) { throw new UnsupportedOperationException(); }

    public String game() { throw new UnsupportedOperationException(); }

    public String build() { throw new UnsupportedOperationException(); }

    public boolean loader() { throw new UnsupportedOperationException(); }

    public String loaderVersion() { throw new UnsupportedOperationException(); }

    public List<String> extraRequests() { throw new UnsupportedOperationException(); }
}
