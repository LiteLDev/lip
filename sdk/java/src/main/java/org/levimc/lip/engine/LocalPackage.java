package org.levimc.lip.engine;

import java.io.File;
import java.util.Arrays;
import java.util.Map;
import java.util.Objects;

/** A local package read from a local path by {@link Engine#readLocal} (protocol/lip-sdk.3.scd, "engine"). */
public final class LocalPackage {
    static final String PACKAGE = "package";

    private final String id, version, name, type;
    private final byte[] manifest;
    final File path;
    final Map<String, byte[]> archiveEntries;
    final String side, platform;
    /** Whether the archive was too large to hold, so that storing it reads it again. */
    boolean reread;

    public LocalPackage(String id, String version, String name, String type, byte[] manifest) {
        this(id, version, name, type, manifest == null ? new byte[0] : manifest.clone(), null, null, null, null);
    }

    LocalPackage(String id, String version, String name, String type, byte[] manifest, File path,
                 Map<String, byte[]> archiveEntries, String side, String platform) {
        this.id = id;
        this.version = version;
        this.name = name;
        this.type = type;
        this.manifest = manifest;
        this.path = path;
        this.archiveEntries = archiveEntries;
        this.side = side;
        this.platform = platform;
    }

    public String id() { return id; }
    public String version() { return version; }
    public String name() { return name; }
    public String type() { return type; }
    public byte[] manifest() { return manifest.clone(); }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof LocalPackage)) return false;
        LocalPackage other = (LocalPackage) o;
        return Objects.equals(id, other.id) && Objects.equals(version, other.version)
                && Objects.equals(name, other.name) && Objects.equals(type, other.type)
                && Arrays.equals(manifest, other.manifest);
    }

    @Override
    public int hashCode() {
        return Objects.hash(id, version, name, type, Arrays.hashCode(manifest));
    }
}
