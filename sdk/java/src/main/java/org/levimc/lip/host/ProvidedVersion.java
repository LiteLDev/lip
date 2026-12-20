package org.levimc.lip.host;

import java.util.Objects;

/** One candidate version returned by {@link SourceProvider#listVersions} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class ProvidedVersion {
    private final String version;

    public ProvidedVersion(String version) {
        this.version = version == null ? "" : version;
    }

    public String version() { return version; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof ProvidedVersion)) return false;
        return version.equals(((ProvidedVersion) o).version);
    }

    @Override
    public int hashCode() {
        return Objects.hash(version);
    }
}
