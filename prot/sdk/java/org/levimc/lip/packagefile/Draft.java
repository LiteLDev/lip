// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

import java.util.List;

import org.levimc.lip.LipException;

/** Editor of a {@code lip.toml} package file (prot/lip-tui.1.scd, "Package file"). */
public final class Draft {
    private Draft() { throw new UnsupportedOperationException(); }

    public List<Issue> check() { throw new UnsupportedOperationException(); }

    public void set(String key, String value) throws LipException { throw new UnsupportedOperationException(); }

    public byte[] save() { throw new UnsupportedOperationException(); }
}
