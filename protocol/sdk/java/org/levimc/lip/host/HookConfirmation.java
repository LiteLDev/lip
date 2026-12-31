// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

import java.util.List;

/** A package whose hook commands require confirmation. */
public final class HookConfirmation {
    public HookConfirmation(String identity, String version, boolean uninstall, List<String> commands) { throw new UnsupportedOperationException(); }

    public String identity() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public boolean uninstall() { throw new UnsupportedOperationException(); }

    public List<String> commands() { throw new UnsupportedOperationException(); }
}
