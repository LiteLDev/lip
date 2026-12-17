// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modorder;

import java.io.File;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** Operations of the module {@code modorder} (prot/lip-sdk.3.scd, "modorder"; prot/lip-modorder.5.scd). */
public final class ModOrder {
    private ModOrder() { throw new UnsupportedOperationException(); }

    public static List<String> compute(File instance, List<String> preferred, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static void write(File instance, List<String> preferred, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static List<String> load(File instance, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static List<String> legacyPreferred(File modsDirectory) { throw new UnsupportedOperationException(); }
}
