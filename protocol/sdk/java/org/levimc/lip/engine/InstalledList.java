// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.engine;

import java.util.List;

/** Installed packages split into explicit and implicit {@code <identity>@<version>} lists. */
public final class InstalledList {
    public InstalledList(List<String> explicit, List<String> implicit) { throw new UnsupportedOperationException(); }

    public List<String> explicit() { throw new UnsupportedOperationException(); }

    public List<String> implicit() { throw new UnsupportedOperationException(); }
}
