// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.serverfiles;

import java.util.List;

/**
 * A property of server.properties (prot/lip-tui.1.scd, "Configuration"): a line that does not start with '#' and
 * contains '='.
 */
public final class ServerProperty {
    private ServerProperty() { throw new UnsupportedOperationException(); }

    public final String key;

    /** The value read. */
    public final String original;

    /** The lines of the comment that follows the property in the file, without their '#'. */
    public final List<String> comment;

    /** The type that the "Allowed values:" line of the comment gives; {@link PropertyType#TEXT} without one. */
    public final PropertyType type;

    /** The value, as the user changed it. */
    public String value() { throw new UnsupportedOperationException(); }

    /** Whether the value is not the one read. */
    public boolean changed() { throw new UnsupportedOperationException(); }
}
