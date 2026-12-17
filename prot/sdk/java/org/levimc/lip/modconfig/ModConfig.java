// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modconfig;

import java.io.File;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** Operations of the module {@code modconfig} (prot/lip-sdk.3.scd, "modconfig"; prot/lip-tui.1.scd). */
public final class ModConfig {
    private ModConfig() { throw new UnsupportedOperationException(); }

    public static List<String> files(File modDirectory) { throw new UnsupportedOperationException(); }

    public static ReadResult read(SchemaSource source, String file, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static CheckResult check(SchemaSource source, String file, Node before, Node after,
            String location, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static void save(SchemaSource source, String file, Node value, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static ConfigEditor edit(SchemaSource source, String file, ReadResult read) { throw new UnsupportedOperationException(); }
}
