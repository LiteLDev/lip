package org.levimc.lip.host;

import java.io.File;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/** One unowned content item returned by {@link AssetHandler#scanUnowned} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class AdoptedContent {
    private final String id;
    private final String version;
    private final String name;
    private final String assetType;
    private final String label;
    private final byte[] manifest;
    private final File contentPath;
    private final String contentFileName;
    private final List<String> files;
    private final Map<String, String> assetData;

    public AdoptedContent(String id, String version, String name, String assetType, String label,
            byte[] manifest, File contentPath, String contentFileName, List<String> files,
            Map<String, String> assetData) {
        this.id = id == null ? "" : id;
        this.version = version == null ? "" : version;
        this.name = name == null ? "" : name;
        this.assetType = assetType == null ? "" : assetType;
        this.label = label == null ? "" : label;
        this.manifest = manifest == null ? new byte[0] : manifest.clone();
        this.contentPath = contentPath;
        this.contentFileName = contentFileName == null ? "" : contentFileName;
        this.files = files == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(files));
        this.assetData = assetData == null ? null
                : Collections.unmodifiableMap(new LinkedHashMap<>(assetData));
    }

    public String id() { return id; }

    public String version() { return version; }

    public String name() { return name; }

    public String assetType() { return assetType; }

    public String label() { return label; }

    public byte[] manifest() { return manifest.clone(); }

    public File contentPath() { return contentPath; }

    public String contentFileName() { return contentFileName; }

    public List<String> files() { return files; }

    public Map<String, String> assetData() { return assetData; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof AdoptedContent)) return false;
        AdoptedContent other = (AdoptedContent) o;
        return id.equals(other.id) && version.equals(other.version) && name.equals(other.name)
                && assetType.equals(other.assetType) && label.equals(other.label)
                && Arrays.equals(manifest, other.manifest)
                && Objects.equals(contentPath, other.contentPath)
                && contentFileName.equals(other.contentFileName)
                && files.equals(other.files)
                && Objects.equals(assetData, other.assetData);
    }

    @Override
    public int hashCode() {
        return Objects.hash(id, version, name, assetType, label, Arrays.hashCode(manifest),
                contentPath, contentFileName, files, assetData);
    }
}
