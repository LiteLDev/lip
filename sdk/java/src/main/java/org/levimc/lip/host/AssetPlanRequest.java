package org.levimc.lip.host;

import java.io.File;
import java.util.Objects;

/** Request passed to {@link AssetHandler#planInstall} during early validation (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class AssetPlanRequest {
    private final File workspace;
    private final String packageIdentity;
    private final String packageVersion;
    private final String assetType;
    private final String assetHint;
    private final ArchiveReader archive;
    private final String existingState;

    public AssetPlanRequest(File workspace, String packageIdentity, String packageVersion,
            String assetType, String assetHint, ArchiveReader archive, String existingState) {
        this.workspace = workspace;
        this.packageIdentity = packageIdentity == null ? "" : packageIdentity;
        this.packageVersion = packageVersion == null ? "" : packageVersion;
        this.assetType = assetType == null ? "" : assetType;
        this.assetHint = assetHint == null ? "" : assetHint;
        this.archive = archive;
        this.existingState = existingState;
    }

    public File workspace() { return workspace; }

    public String packageIdentity() { return packageIdentity; }

    public String packageVersion() { return packageVersion; }

    public String assetType() { return assetType; }

    public String assetHint() { return assetHint; }

    public ArchiveReader archive() { return archive; }

    public String existingState() { return existingState; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof AssetPlanRequest)) return false;
        AssetPlanRequest other = (AssetPlanRequest) o;
        return Objects.equals(workspace, other.workspace)
                && Objects.equals(packageIdentity, other.packageIdentity)
                && Objects.equals(packageVersion, other.packageVersion)
                && Objects.equals(assetType, other.assetType)
                && Objects.equals(assetHint, other.assetHint)
                && Objects.equals(archive, other.archive)
                && Objects.equals(existingState, other.existingState);
    }

    @Override
    public int hashCode() {
        return Objects.hash(workspace, packageIdentity, packageVersion, assetType, assetHint, archive, existingState);
    }
}
