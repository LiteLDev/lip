// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modconfig;

import java.io.File;

import org.levimc.lip.host.Host;

/** Mod directory and host interfaces used to load and cache schemas (prot/lip-sdk.3.scd, "modconfig"). */
public final class SchemaSource {
    public SchemaSource(File modDirectory, Host host) { throw new UnsupportedOperationException(); }

    public File modDirectory() { throw new UnsupportedOperationException(); }

    public Host host() { throw new UnsupportedOperationException(); }
}
