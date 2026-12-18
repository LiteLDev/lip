package org.levimc.lip.host;

import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/**
 * One package's files, asset types and persisted {@code asset_data} passed to
 * {@link AssetHandler#finalizeAssets} and {@link AssetHandler#scanUnowned}.
 */
public final class PackageAssetState {
    private final String identity;
    private final List<String> files;
    private final List<String> assetTypes;
    private final Map<String, String> assetData;

    public PackageAssetState(String identity, List<String> files, List<String> assetTypes,
            Map<String, String> assetData) {
        this.identity = identity == null ? "" : identity;
        this.files = files == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(files));
        this.assetTypes = assetTypes == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(assetTypes));
        this.assetData = assetData == null ? null
                : Collections.unmodifiableMap(new LinkedHashMap<>(assetData));
    }

    public String identity() { return identity; }

    public List<String> files() { return files; }

    public List<String> assetTypes() { return assetTypes; }

    public Map<String, String> assetData() { return assetData; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof PackageAssetState)) return false;
        PackageAssetState other = (PackageAssetState) o;
        return identity.equals(other.identity) && files.equals(other.files)
                && assetTypes.equals(other.assetTypes) && Objects.equals(assetData, other.assetData);
    }

    @Override
    public int hashCode() {
        return Objects.hash(identity, files, assetTypes, assetData);
    }
}
