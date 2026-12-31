// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

/** One file write returned by {@link AssetHandler#finalizeAssets}. */
public final class FileWrite {
    public FileWrite(String path, byte[] content) { throw new UnsupportedOperationException(); }

    public String path() { throw new UnsupportedOperationException(); }

    public byte[] content() { throw new UnsupportedOperationException(); }
}
