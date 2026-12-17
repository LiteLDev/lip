// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.serverfiles;

import java.util.List;

import org.levimc.lip.LipException;

/** Pure text operations on {@code server.properties}, {@code allowlist.json} and {@code permissions.json} (prot/lip-sdk.3.scd, "serverfiles"). */
public final class ServerFiles {
    private ServerFiles() { throw new UnsupportedOperationException(); }

    public static final List<PropertyType> PROPERTIES = null;

    public static ServerProperties parseProperties(String text) { throw new UnsupportedOperationException(); }

    public static String addPlayer(String text, String list, Player player) throws LipException { throw new UnsupportedOperationException(); }

    public static String removePlayer(String text, String list, String name) throws LipException { throw new UnsupportedOperationException(); }
}
