// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

/** A file of another installed package overridden by a package (protocol/state.json.5.scd). */
public final class Override {
    public Override(String path, String owner, String backup, boolean executable) { throw new UnsupportedOperationException(); }

    public String path() { throw new UnsupportedOperationException(); }

    public String owner() { throw new UnsupportedOperationException(); }

    public String backup() { throw new UnsupportedOperationException(); }

    public boolean executable() { throw new UnsupportedOperationException(); }
}
