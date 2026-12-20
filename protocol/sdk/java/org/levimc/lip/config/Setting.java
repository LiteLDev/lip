// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.config;

/** A configuration key and its effective value (null when unset without a default). */
public final class Setting {
    public Setting(String key, String value) { throw new UnsupportedOperationException(); }

    public String key() { throw new UnsupportedOperationException(); }

    public String value() { throw new UnsupportedOperationException(); }
}
