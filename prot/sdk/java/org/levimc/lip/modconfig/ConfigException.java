// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

/** A failure of reading, checking or writing a configuration file, with a code the screen maps to a text. */
public final class ConfigException extends Exception {
    private ConfigException() { throw new UnsupportedOperationException(); }

    public static final String PATH = "ERR_MODCFG_PATH";

    public static final String READ = "ERR_MODCFG_READ";

    public static final String PARSE = "ERR_MODCFG_PARSE";

    public static final String VALUE = "ERR_MODCFG_VALUE";

    public static final String WRITE = "ERR_MODCFG_WRITE";

    public String code() { throw new UnsupportedOperationException(); }
}
