// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.versions;

import java.util.List;

/** A parsed SemVer 2.0.0 version without a leading {@code v}. */
public final class SemVer {
    public SemVer(long major, long minor, long patch, List<String> prerelease, List<String> build) { throw new UnsupportedOperationException(); }

    public long major() { throw new UnsupportedOperationException(); }

    public long minor() { throw new UnsupportedOperationException(); }

    public long patch() { throw new UnsupportedOperationException(); }

    public List<String> prerelease() { throw new UnsupportedOperationException(); }

    public List<String> build() { throw new UnsupportedOperationException(); }
}
