// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.packagefile;

import java.util.List;

import org.levimc.lip.LipException;

/** A parsed package file with templates rendered (protocol/lip.toml.5.scd; protocol/lip-sdk.3.scd, "packagefile"). */
public final class PackageFileDocument {
    private PackageFileDocument() { throw new UnsupportedOperationException(); }

    public int format() { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public String version() { throw new UnsupportedOperationException(); }

    public Info info() { throw new UnsupportedOperationException(); }

    public List<VariantEntries> variants() { throw new UnsupportedOperationException(); }

    public byte[] serialize() throws LipException { throw new UnsupportedOperationException(); }

    public Entry selectEntry(String variant, String side, String platform) { throw new UnsupportedOperationException(); }
}
