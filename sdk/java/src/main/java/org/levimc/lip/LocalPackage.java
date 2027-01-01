package org.levimc.lip;

import org.levimc.lip.internal.engine.LocalContent;

/** A package read from a local path by {@link Lip#readLocal} (protocol/lip-sdk.3.scd, "Lip"). */
public final class LocalPackage {
    /** What was read, with where it was read from, for {@link Lip#store}. */
    final LocalContent content;

    public LocalPackage(String id, String version, String name, String type, byte[] manifest) {
        this(new LocalContent(id, version, name, type, manifest == null ? new byte[0] : manifest.clone()));
    }

    LocalPackage(LocalContent content) {
        this.content = content;
    }

    public String id() { return content.id; }

    public String version() { return content.version; }

    public String name() { return content.name; }

    public String type() { return content.type; }

    public byte[] manifest() { return content.manifest(); }

    @Override
    public boolean equals(Object o) {
        return o instanceof LocalPackage && ((LocalPackage) o).content.equals(content);
    }

    @Override
    public int hashCode() {
        return content.hashCode();
    }
}
