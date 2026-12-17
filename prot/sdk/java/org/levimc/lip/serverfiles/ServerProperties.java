// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.serverfiles;

import org.levimc.lip.LipException;

/** Parsed {@code server.properties} document (prot/lip-sdk.3.scd, "serverfiles"). */
public final class ServerProperties {
    private ServerProperties() { throw new UnsupportedOperationException(); }

    public String get(String key) { throw new UnsupportedOperationException(); }

    public void set(String key, String value) throws LipException { throw new UnsupportedOperationException(); }

    public String serialize() { throw new UnsupportedOperationException(); }
}
