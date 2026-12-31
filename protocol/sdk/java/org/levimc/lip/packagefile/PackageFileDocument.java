// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.packagefile;

import java.util.List;

import org.levimc.lip.LipException;

/** A parsed package file with templates rendered. */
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
