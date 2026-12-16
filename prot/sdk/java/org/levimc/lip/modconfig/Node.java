// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

import java.util.List;

/**
 * A JSON value as an editor edits it (prot/lip-sdk.3.scd, "modconfig": {@code Node { type, text, bool, keys, children }}). It
 * keeps the order of the members and the text of numbers.
 *
 * <pre>
 * object   keys().get(i) names children().get(i)
 * array    children()
 * string   text()
 * number   text(), the JSON text of the number
 * boolean  bool()
 * null     nothing
 * </pre>
 */
public final class Node {
    public static final String OBJECT = "object";
    public static final String ARRAY = "array";
    public static final String STRING = "string";
    public static final String NUMBER = "number";
    public static final String BOOLEAN = "boolean";
    public static final String NULL = "null";

    /** A node; null lists are empty, a null text is "". */
    public Node(String type, String text, boolean bool, List<String> keys, List<Node> children) { throw new UnsupportedOperationException(); }

    /** One of {@link #OBJECT}, {@link #ARRAY}, {@link #STRING}, {@link #NUMBER}, {@link #BOOLEAN} and {@link #NULL}. */
    public String type() { throw new UnsupportedOperationException(); }

    /** The string, or the JSON text of the number; "" otherwise. */
    public String text() { throw new UnsupportedOperationException(); }

    /** The boolean; false otherwise. */
    public boolean bool() { throw new UnsupportedOperationException(); }

    /** The names of the members of an object, in order; empty otherwise. */
    public List<String> keys() { throw new UnsupportedOperationException(); }

    /** The members of an object or the elements of an array, in order; empty otherwise. */
    public List<Node> children() { throw new UnsupportedOperationException(); }

    @Override
    public boolean equals(Object o) { throw new UnsupportedOperationException(); }

    @Override
    public int hashCode() { throw new UnsupportedOperationException(); }

    /** The JSON text of the value, or the reason for a malformed node. */
    @Override
    public String toString() { throw new UnsupportedOperationException(); }
}
