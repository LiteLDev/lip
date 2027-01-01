package org.levimc.lip.internal.engine;

import java.io.File;
import java.util.Arrays;
import java.util.Map;
import java.util.Objects;

/** A package read from a local path, with what {@link Engine#store} needs to keep its archive. */
public final class LocalContent {
    static final String PACKAGE = "package";

    public final String id, version, name, type;
    private final byte[] manifest;
    final File path;
    final Map<String, byte[]> archiveEntries;
    final String side, platform;
    /** Whether the archive was too large to hold, so that storing it reads it again. */
    final boolean reread;

    /** A package that was not read from a path. */
    public LocalContent(String id, String version, String name, String type, byte[] manifest) {
        this(id, version, name, type, manifest, null, null, null, null, false);
    }

    LocalContent(String id, String version, String name, String type, byte[] manifest, File path,
                 Map<String, byte[]> archiveEntries, String side, String platform, boolean reread) {
        this.id = id;
        this.version = version;
        this.name = name;
        this.type = type;
        this.manifest = manifest;
        this.path = path;
        this.archiveEntries = archiveEntries;
        this.side = side;
        this.platform = platform;
        this.reread = reread;
    }

    public byte[] manifest() {
        return manifest.clone();
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof LocalContent)) return false;
        LocalContent other = (LocalContent) o;
        return Objects.equals(id, other.id) && Objects.equals(version, other.version)
                && Objects.equals(name, other.name) && Objects.equals(type, other.type)
                && Arrays.equals(manifest, other.manifest);
    }

    @Override
    public int hashCode() {
        return Objects.hash(id, version, name, type, Arrays.hashCode(manifest));
    }
}
