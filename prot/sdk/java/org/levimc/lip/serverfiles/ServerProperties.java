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
 * server.properties, the file of the properties of the server, edited by replacing the values of the properties that
 * the user changed and nothing else (prot/lip-tui.1.scd, "Configuration"). Pure text: reading and writing the file is the
 * caller's.
 */
public final class ServerProperties {
    private ServerProperties() { throw new UnsupportedOperationException(); }

    public static final String FILE_NAME = "server.properties";

    // What is left of a list of quoted choices: "a", "b", or "c".
    // "Integers in the range [1, 65535]", "0-65535".
    // "Any positive integer", "Any non-negative integer.", "Positive integer equal to 5 or greater."; not "A positive
    // integer ..., or "unlimited"", which has a quoted choice.
    // "..., or 0 to disable limits", "If set to 0 or removed then ...".
    // "at least 5", "equal to 5 or greater".
    // "no greater than 2147483647", "at most 8".

    /** The properties, in the order of the file. */
    public List<ServerProperty> properties() { throw new UnsupportedOperationException(); }

    /** Whether a property was changed. */
    public boolean changed() { throw new UnsupportedOperationException(); }

    /** Reads the text of server.properties. */
    public static ServerProperties parse(String text) { throw new UnsupportedOperationException(); }

    /** The value of the first property of {@code key}; null when there is none. */
    public String get(String key) { throw new UnsupportedOperationException(); }

    /** The first property of {@code key}; null when there is none. */
    public ServerProperty find(String key) { throw new UnsupportedOperationException(); }

    /**
     * Sets the value of the first property of {@code key}; throws IllegalArgumentException when there is none, or the
     * value is not of its type.
     */
    public void set(String key, String value) { throw new UnsupportedOperationException(); }

    /** Sets the value of a property of this file; throws IllegalArgumentException when it is not of its type. */
    public void set(ServerProperty property, String value) { throw new UnsupportedOperationException(); }

    /** Gives a property back the value read, whatever its type. */
    public static void reset(ServerProperty property) { throw new UnsupportedOperationException(); }

    /** The file with the values of the changed properties replaced, every other character kept. */
    public String serialize() { throw new UnsupportedOperationException(); }
}
