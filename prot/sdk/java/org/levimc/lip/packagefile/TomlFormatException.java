// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

/**
 * A file that is not a TOML file of the kind lip reads (prot/lip-protocol.7.scd, "Files"): not UTF-8 text, not TOML,
 * or holding a value that JSON cannot represent. The message says what is wrong, and where when that is known; it
 * does not name the file.
 */
public class TomlFormatException extends IllegalArgumentException {
    public TomlFormatException(String message) { throw new UnsupportedOperationException(); }

    public TomlFormatException(String message, Throwable cause) { throw new UnsupportedOperationException(); }
}
