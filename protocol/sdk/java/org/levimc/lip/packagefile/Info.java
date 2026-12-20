// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

import java.util.List;

/** The {@code info} table of a package file (protocol/lip.toml.5.scd, "Keys"). */
public final class Info {
    public Info(String name, String description, List<String> tags, String logo) { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }

    public String description() { throw new UnsupportedOperationException(); }

    public List<String> tags() { throw new UnsupportedOperationException(); }

    public String logo() { throw new UnsupportedOperationException(); }
}
