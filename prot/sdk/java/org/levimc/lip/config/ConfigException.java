// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.config;

import org.levimc.lip.LipException;

/**
 * A failure of {@link ConfigStore}; {@link #kind()} says which. Its code: {@code ERR_PKG_INVALID_ARGUMENT} for
 * {@code KEY} and {@code VALUE}, {@code ERR_TOML_PARSE} for {@code FILE}, {@code ERR_PKG_OPERATION_FAILED} for
 * {@code IO}.
 */
public final class ConfigException extends LipException {
    private ConfigException() { super(null, null); throw new UnsupportedOperationException(); }

    public enum Kind {
        /** A name that is not a configuration key of the scope. */
        KEY,
        /** A value that is not valid for its key: a file with it would be invalid against the schema of the scope. */
        VALUE,
        /** A configuration file (or {@code liprc.json}) that cannot be read, and is read as giving no key a value. */
        FILE,
        /** A configuration file that cannot be written, or a config directory or workspace that is unknown. */
        IO;
    }

    public Kind kind() { throw new UnsupportedOperationException(); }

    /** The key of a {@code KEY} or {@code VALUE} failure; null otherwise. */
    public String key() { throw new UnsupportedOperationException(); }

    /** The path of a {@code FILE} or {@code IO} failure; null when none. */
    public String path() { throw new UnsupportedOperationException(); }
}
