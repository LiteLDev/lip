package org.levimc.lip.host;

import java.util.Arrays;
import java.util.Objects;

/** One file write planned by {@link AssetHandler#planInstall} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class PlannedWrite {
    private final String dest;
    private final ArchiveReader sourceArchive;
    private final String sourceKey;
    private final byte[] content;
    private final boolean owned;
    private final boolean skipIfExists;

    public PlannedWrite(String dest, ArchiveReader sourceArchive, String sourceKey, byte[] content,
            boolean owned, boolean skipIfExists) {
        this.dest = dest == null ? "" : dest;
        this.sourceArchive = sourceArchive;
        this.sourceKey = sourceKey;
        this.content = content == null ? null : content.clone();
        this.owned = owned;
        this.skipIfExists = skipIfExists;
    }

    public String dest() { return dest; }

    public ArchiveReader sourceArchive() { return sourceArchive; }

    public String sourceKey() { return sourceKey; }

    public byte[] content() { return content == null ? null : content.clone(); }

    public boolean owned() { return owned; }

    public boolean skipIfExists() { return skipIfExists; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof PlannedWrite)) return false;
        PlannedWrite other = (PlannedWrite) o;
        return owned == other.owned && skipIfExists == other.skipIfExists
                && Objects.equals(dest, other.dest)
                && Objects.equals(sourceArchive, other.sourceArchive)
                && Objects.equals(sourceKey, other.sourceKey)
                && Arrays.equals(content, other.content);
    }

    @Override
    public int hashCode() {
        return Objects.hash(dest, sourceArchive, sourceKey, Arrays.hashCode(content), owned, skipIfExists);
    }
}
