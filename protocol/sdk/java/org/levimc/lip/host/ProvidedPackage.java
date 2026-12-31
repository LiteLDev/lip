// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

/** Synthetic package returned by {@link SourceProvider#readPackage} or {@link SourceProvider#readLocal}. */
public final class ProvidedPackage {
    public ProvidedPackage(byte[] manifest, ArchiveReader archive, boolean localStore,
            String contentType, String name) { throw new UnsupportedOperationException(); }

    public byte[] manifest() { throw new UnsupportedOperationException(); }

    public ArchiveReader archive() { throw new UnsupportedOperationException(); }

    public boolean localStore() { throw new UnsupportedOperationException(); }

    public String contentType() { throw new UnsupportedOperationException(); }

    public String name() { throw new UnsupportedOperationException(); }
}
