// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.versions;

import java.util.List;

/** A parsed SemVer 2.0.0 version without a leading {@code v} (protocol/lip-sdk.3.scd, "versions"). */
public final class SemVer {
    public SemVer(long major, long minor, long patch, List<String> prerelease, List<String> build) { throw new UnsupportedOperationException(); }

    public long major() { throw new UnsupportedOperationException(); }

    public long minor() { throw new UnsupportedOperationException(); }

    public long patch() { throw new UnsupportedOperationException(); }

    public List<String> prerelease() { throw new UnsupportedOperationException(); }

    public List<String> build() { throw new UnsupportedOperationException(); }
}
