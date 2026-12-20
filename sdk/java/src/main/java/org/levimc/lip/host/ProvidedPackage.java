package org.levimc.lip.host;

import java.util.Arrays;
import java.util.Objects;

/** Synthetic package returned by {@link SourceProvider#readPackage} or {@link SourceProvider#readLocal} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class ProvidedPackage {
    private final byte[] manifest;
    private final ArchiveReader archive;
    private final boolean localStore;
    private final String contentType;
    private final String name;

    public ProvidedPackage(byte[] manifest, ArchiveReader archive, boolean localStore,
            String contentType, String name) {
        this.manifest = manifest == null ? null : manifest.clone();
        this.archive = archive;
        this.localStore = localStore;
        this.contentType = contentType;
        this.name = name;
    }

    public byte[] manifest() { return manifest == null ? null : manifest.clone(); }

    public ArchiveReader archive() { return archive; }

    public boolean localStore() { return localStore; }

    public String contentType() { return contentType; }

    public String name() { return name; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof ProvidedPackage)) return false;
        ProvidedPackage other = (ProvidedPackage) o;
        return localStore == other.localStore
                && Arrays.equals(manifest, other.manifest)
                && Objects.equals(archive, other.archive)
                && Objects.equals(contentType, other.contentType)
                && Objects.equals(name, other.name);
    }

    @Override
    public int hashCode() {
        return Objects.hash(Arrays.hashCode(manifest), archive, localStore, contentType, name);
    }
}
