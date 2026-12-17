// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import org.levimc.lip.LipException;
import java.util.List;

/**
 * The editor of a package file (prot/lip-tui.1.scd, "Package file"): the values of a {@code lip.toml} as written,
 * each template as written, changed by {@link #set}, checked by {@link #check} and written by {@link #save} with the
 * rest of the text kept as it is.
 *
 * <p>A key is a dotted TOML key (prot/lip.toml.5.scd, "Keys") in which a segment that is a decimal integer is the
 * index of an element of an array, such as {@code variants."".0.deps."github.com/a/b"}; an index equal to the length
 * of the array appends to it.
 */
public final class Draft {
    /**
     * The draft of a {@code lip.toml}, or, for null, of a new one as {@code lip pkg init} writes it with an empty id.
     * Fails with {@code ERR_TOML_PARSE} when the text is not TOML.
     */
    public Draft(byte[] text) throws LipException { throw new UnsupportedOperationException(); }

    /** The problems of the values, each at its key; "" for the file as a whole. */
    public List<Issue> check() { throw new UnsupportedOperationException(); }

    /**
     * Sets the value at a key to a TOML value, such as {@code "1.0.0"}, {@code ["a"]} or {@code { src = "a" }}, creating
     * the tables and arrays on the way; null removes it. Fails with {@code ERR_PKG_INVALID_ARGUMENT} when the key or the
     * value is not one, or the key goes through a value that is neither a table nor an array.
     */
    public void set(String key, String value) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * The text of the package file with the values set: the text read, unchanged where the values are, or written whole
     * when it cannot be kept; a byte order mark that it had is kept.
     */
    public byte[] save() { throw new UnsupportedOperationException(); }
}
