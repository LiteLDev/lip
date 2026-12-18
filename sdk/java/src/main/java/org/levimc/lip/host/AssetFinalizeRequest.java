package org.levimc.lip.host;

import java.io.File;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Request passed to {@link AssetHandler#finalizeAssets} inside the active transaction before commit. */
public final class AssetFinalizeRequest {
    private final File workspace;
    private final List<PackageAssetState> installed;
    private final List<PackageAssetState> uninstalled;

    public AssetFinalizeRequest(File workspace, List<PackageAssetState> installed,
            List<PackageAssetState> uninstalled) {
        this.workspace = workspace;
        this.installed = installed == null ? Collections.<PackageAssetState>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(installed));
        this.uninstalled = uninstalled == null ? Collections.<PackageAssetState>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(uninstalled));
    }

    public File workspace() { return workspace; }

    public List<PackageAssetState> installed() { return installed; }

    public List<PackageAssetState> uninstalled() { return uninstalled; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof AssetFinalizeRequest)) return false;
        AssetFinalizeRequest other = (AssetFinalizeRequest) o;
        return Objects.equals(workspace, other.workspace)
                && installed.equals(other.installed)
                && uninstalled.equals(other.uninstalled);
    }

    @Override
    public int hashCode() {
        return Objects.hash(workspace, installed, uninstalled);
    }
}
