// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.engine;

import java.util.List;

/** Environment options for {@link EngineFactory#open}: {@link #side()} is "server" or "client". */
public final class EngineOptions {
    public EngineOptions(String side, String platform, String githubProxy,
            boolean legacyRoleVariants) { throw new UnsupportedOperationException(); }

    public EngineOptions(String side, String platform, String githubProxy,
            boolean legacyRoleVariants, List<String> protectedDirs) { throw new UnsupportedOperationException(); }

    /** {@code concurrent} lets operations on one workspace overlap. */
    public EngineOptions(String side, String platform, String githubProxy,
            boolean legacyRoleVariants, List<String> protectedDirs, boolean concurrent) { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public String githubProxy() { throw new UnsupportedOperationException(); }

    public boolean legacyRoleVariants() { throw new UnsupportedOperationException(); }

    public List<String> protectedDirs() { throw new UnsupportedOperationException(); }

    public boolean concurrent() { throw new UnsupportedOperationException(); }
}
