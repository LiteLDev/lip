// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.sources;

import java.io.File;

import org.levimc.lip.LipException;

/** Operations of the module {@code sources} (protocol/lip-sdk.3.scd, "sources"; protocol/lip-package.7.scd). */
public final class Sources {
    private Sources() { throw new UnsupportedOperationException(); }

    public static ArchiveSource directory(File path) throws LipException { throw new UnsupportedOperationException(); }

    public static ArchiveSource zip(File path) throws LipException { throw new UnsupportedOperationException(); }
}
