// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

import java.util.List;

/**
 * The environment of the workspaces of the host: {@link #side()} is "server" or "client", {@link #protectedDirs()}
 * names workspace-relative root directories that are never deleted, and {@link #concurrent()} lets operations on one
 * workspace overlap.
 */
public final class Profile {
    public Profile(String side, String platform) { throw new UnsupportedOperationException(); }

    public Profile(String side, String platform, boolean legacyRoleVariants, List<String> protectedDirs,
            boolean concurrent) { throw new UnsupportedOperationException(); }

    public String side() { throw new UnsupportedOperationException(); }

    public String platform() { throw new UnsupportedOperationException(); }

    public boolean legacyRoleVariants() { throw new UnsupportedOperationException(); }

    public List<String> protectedDirs() { throw new UnsupportedOperationException(); }

    public boolean concurrent() { throw new UnsupportedOperationException(); }
}
