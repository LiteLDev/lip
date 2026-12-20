package org.levimc.lip.host;

import java.util.Objects;

import org.levimc.lip.versions.GameVersion;

/** Remote source location and workspace environment passed to {@link SourceProvider} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class SourceQuery {
    private final String location;
    private final String variant;
    private final String side;
    private final String platform;
    private final GameVersion gameVersion;

    public SourceQuery(String location, String variant, String side, String platform,
            GameVersion gameVersion) {
        this.location = location == null ? "" : location;
        this.variant = variant == null ? "" : variant;
        this.side = side == null ? "" : side;
        this.platform = platform == null ? "" : platform;
        this.gameVersion = gameVersion;
    }

    public String location() { return location; }

    public String variant() { return variant; }

    public String side() { return side; }

    public String platform() { return platform; }

    public GameVersion gameVersion() { return gameVersion; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof SourceQuery)) return false;
        SourceQuery other = (SourceQuery) o;
        return location.equals(other.location) && variant.equals(other.variant)
                && side.equals(other.side) && platform.equals(other.platform)
                && Objects.equals(gameVersion, other.gameVersion);
    }

    @Override
    public int hashCode() {
        return Objects.hash(location, variant, side, platform, gameVersion);
    }
}
