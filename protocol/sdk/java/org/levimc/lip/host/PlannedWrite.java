// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

/** One file write planned by {@link AssetHandler#planInstall}. */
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
