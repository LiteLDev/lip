package org.levimc.lip.host;

import java.io.File;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Request passed to {@link AssetHandler#scanUnowned} during {@code Engine.adopt} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class UnownedScanRequest {
    private final File workspace;
    private final String side;
    private final String platform;
    private final List<PackageAssetState> installed;

    public UnownedScanRequest(File workspace, String side, String platform,
            List<PackageAssetState> installed) {
        this.workspace = workspace;
        this.side = side == null ? "" : side;
        this.platform = platform == null ? "" : platform;
        this.installed = installed == null ? Collections.<PackageAssetState>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(installed));
    }

    public File workspace() { return workspace; }

    public String side() { return side; }

    public String platform() { return platform; }

    public List<PackageAssetState> installed() { return installed; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof UnownedScanRequest)) return false;
        UnownedScanRequest other = (UnownedScanRequest) o;
        return Objects.equals(workspace, other.workspace)
                && side.equals(other.side)
                && platform.equals(other.platform)
                && installed.equals(other.installed);
    }

    @Override
    public int hashCode() {
        return Objects.hash(workspace, side, platform, installed);
    }
}
