// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

import java.util.List;

/** An asset of an entry (protocol/lip.toml.5.scd, "Keys"). */
public final class Asset {
    public Asset(String type, List<String> urls, String src, List<Place> place) { throw new UnsupportedOperationException(); }

    public String type() { throw new UnsupportedOperationException(); }

    public List<String> urls() { throw new UnsupportedOperationException(); }

    public String src() { throw new UnsupportedOperationException(); }

    public List<Place> place() { throw new UnsupportedOperationException(); }
}
