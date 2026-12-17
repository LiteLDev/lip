// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modconfig;

import java.util.List;

/** Order-preserving JSON/TOML value tree node (prot/lip-sdk.3.scd, "modconfig"). */
public final class Node {
    public Node(String type, String text, boolean bool, List<String> keys, List<Node> children) { throw new UnsupportedOperationException(); }

    public String type() { throw new UnsupportedOperationException(); }

    public String text() { throw new UnsupportedOperationException(); }

    public boolean bool() { throw new UnsupportedOperationException(); }

    public List<String> keys() { throw new UnsupportedOperationException(); }

    public List<Node> children() { throw new UnsupportedOperationException(); }
}
