// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.packagefile;

import java.util.List;

/** Hook commands of an entry. */
public final class Hooks {
    public Hooks(List<String> preInstall, List<String> postInstall,
            List<String> preUninstall, List<String> postUninstall) { throw new UnsupportedOperationException(); }

    public List<String> preInstall() { throw new UnsupportedOperationException(); }

    public List<String> postInstall() { throw new UnsupportedOperationException(); }

    public List<String> preUninstall() { throw new UnsupportedOperationException(); }

    public List<String> postUninstall() { throw new UnsupportedOperationException(); }
}
