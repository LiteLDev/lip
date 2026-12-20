// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

/** One file write planned by {@link AssetHandler#planInstall} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class PlannedWrite {
    public PlannedWrite(String dest, ArchiveReader sourceArchive, String sourceKey, byte[] content,
            boolean owned, boolean skipIfExists) { throw new UnsupportedOperationException(); }

    public String dest() { throw new UnsupportedOperationException(); }

    public ArchiveReader sourceArchive() { throw new UnsupportedOperationException(); }

    public String sourceKey() { throw new UnsupportedOperationException(); }

    public byte[] content() { throw new UnsupportedOperationException(); }

    public boolean owned() { throw new UnsupportedOperationException(); }

    public boolean skipIfExists() { throw new UnsupportedOperationException(); }
}
