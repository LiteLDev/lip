package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.LipException;
import org.levimc.lip.internal.toml.TomlJson;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;

/**
 * A package file read and validated, its templates rendered (protocol/lip.toml.5.scd): the data type {@code PackageFile}
 * of protocol/lip-sdk.3.scd, "Module names". Members that the protocol does not describe are kept, and
 * {@link #serialize} writes them back. Immutable.
 */
public final class PackageFileDocument {
    private final PackageDocument document;
    private final Info info;
    private final List<VariantEntries> variants;

    PackageFileDocument(PackageDocument document) {
        this.document = document;
        JsonObject json = document.json;
        JsonElement i = json.get("info");
        this.info = i != null && i.isJsonObject()
                ? new Info(document.name, document.description, document.tags, document.logo) : null;
        List<VariantEntries> out = new ArrayList<>();
        for (Map.Entry<String, List<PackageDocument.Entry>> v : document.variants.entrySet()) {
            List<Entry> entries = new ArrayList<>();
            for (PackageDocument.Entry e : v.getValue()) entries.add(entry(e));
            out.add(new VariantEntries(v.getKey(), entries));
        }
        this.variants = Collections.unmodifiableList(out);
    }

    private static Entry entry(PackageDocument.Entry e) {
        List<Dependency> deps = new ArrayList<>();
        for (Map.Entry<String, String> d : e.deps.entrySet()) deps.add(new Dependency(d.getKey(), d.getValue()));
        List<Asset> assets = new ArrayList<>();
        for (PackageDocument.Asset a : e.assets) {
            List<Place> place = new ArrayList<>();
            for (PackageDocument.Place p : a.place) place.add(new Place(p.src, p.dest));
            assets.add(new Asset(a.type, a.urls, a.src, place));
        }
        return new Entry(e.side, e.platform, deps, e.modpack, assets, e.preserve, e.purge,
                new Hooks(e.preInstall, e.postInstall, e.preUninstall, e.postUninstall));
    }

    /** The internal form, for the operations of this package. */
    PackageDocument document() {
        return document;
    }

    /** 4. */
    public int format() {
        return PackageFileParser.FORMAT;
    }

    public String id() {
        return document.id;
    }

    public String version() {
        return document.version;
    }

    /** Null when the file has no {@code info}. */
    public Info info() {
        return info;
    }

    /** The variants, in the order of the file. */
    public List<VariantEntries> variants() {
        return variants;
    }

    /** The package file as TOML (protocol/lip-protocol.7.scd, "Files"), with every member it was read with. */
    public byte[] serialize() throws LipException {
        return TomlJson.serializeToUtf8Bytes(document.json);
    }

    /**
     * The entry of the variant ("" for the default one) for the environment (side, platform), or null when it has
     * none (protocol/lip-package.7.scd, "Resolution", step 2).
     */
    public Entry selectEntry(String variant, String side, String platform) {
        for (VariantEntries v : variants) {
            if (!v.name().equals(variant)) continue;
            for (Entry e : v.entries()) if (e.side().equals(side) && e.platform().equals(platform)) return e;
        }
        return null;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        return o instanceof PackageFileDocument && ((PackageFileDocument) o).document.json.equals(document.json);
    }

    @java.lang.Override
    public int hashCode() {
        return document.json.hashCode();
    }

    @java.lang.Override
    public String toString() {
        return "PackageFile{" + document.json + "}";
    }
}
