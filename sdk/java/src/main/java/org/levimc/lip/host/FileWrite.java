package org.levimc.lip.host;

import java.util.Arrays;
import java.util.Objects;

/** One journaled file write returned by {@link AssetHandler#finalizeAssets} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class FileWrite {
    private final String path;
    private final byte[] content;

    public FileWrite(String path, byte[] content) {
        this.path = path == null ? "" : path;
        this.content = content == null ? new byte[0] : content.clone();
    }

    public String path() { return path; }

    public byte[] content() { return content.clone(); }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof FileWrite)) return false;
        FileWrite other = (FileWrite) o;
        return path.equals(other.path) && Arrays.equals(content, other.content);
    }

    @Override
    public int hashCode() {
        return Objects.hash(path, Arrays.hashCode(content));
    }
}
