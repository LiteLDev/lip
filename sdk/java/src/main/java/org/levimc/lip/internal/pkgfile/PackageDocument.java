package org.levimc.lip.internal.pkgfile;

import com.google.gson.JsonObject;

import java.util.Collections;
import java.util.List;
import java.util.Map;

/**
 * A package file read and validated (protocol/lip.toml.5.scd, protocol/schemas/lip.schema.toml), its templates rendered: from a
 * {@code lip.toml} or derived from a {@code tooth.json} ({@link PackageFileParser}). Members that the protocol does not
 * describe are kept in {@link #json} and otherwise ignored. Immutable.
 */
public final class PackageDocument {
    /** The package file as a JSON value: what the state file records as the manifest of a package. */
    public final JsonObject json;

    public final String id;

    public final String version;

    /** The members of {@code info}; null for those it does not have, and {@code tags} empty. */
    public final String name, description, logo;

    public final List<String> tags;

    /** The file of the archive that the package file was read from: {@code lip.toml} or {@code tooth.json}. */
    public final String packageFile;

    /** Variant name ("" for the default variant) to its entries, in the order of the file. */
    public final Map<String, List<Entry>> variants;

    PackageDocument(JsonObject json, String packageFile, String id, String version, String name, String description,
            String logo, List<String> tags, Map<String, List<Entry>> variants) {
        this.json = json.deepCopy();
        this.packageFile = packageFile;
        this.id = id;
        this.version = version;
        this.name = name;
        this.description = description;
        this.logo = logo;
        this.tags = Collections.unmodifiableList(tags);
        this.variants = Collections.unmodifiableMap(variants);
    }

    /**
     * The entry of the variant {@code variant} ("" for the default one) for the environment (side, platform), or
     * null when it has none (protocol/lip-package.7.scd, "Resolution").
     */
    public Entry entry(String variant, String side, String platform) {
        List<Entry> entries = variants.get(variant);
        if (entries != null) {
            for (Entry e : entries) if (e.side.equals(side) && e.platform.equals(platform)) return e;
        }
        return null;
    }

    /** An entry of a variant. */
    public static final class Entry {
        public final String side, platform;

        /**
         * Dependency key ({@code <id>} or {@code <id>#<variant>}, a name without '/' expanded to
         * {@code github.com/LiteLDev/<name>}) to range, without fake dependencies, in the order of the file. The game
         * dependency is kept as written: {@code github.com/LiteLDev/minecraft} or its alias {@code github.com/LiteLDev/bds}.
         */
        public final Map<String, String> deps;

        /** Whether {@code deps} has the fake dependency {@code @modpack}: the entry is that of a modpack. */
        public final boolean modpack;

        /** Whether {@code deps} has the fake dependency {@code @library}: the package is a prerequisite library. */
        public final boolean library;

        public final List<Asset> assets;

        public final List<String> preserve, purge;

        public final List<String> preInstall, postInstall, preUninstall, postUninstall;

        Entry(String side, String platform, Map<String, String> deps, boolean modpack, boolean library, List<Asset> assets,
                List<String> preserve, List<String> purge, List<String> preInstall, List<String> postInstall,
                List<String> preUninstall, List<String> postUninstall) {
            this.side = side;
            this.platform = platform;
            this.deps = Collections.unmodifiableMap(deps);
            this.modpack = modpack;
            this.library = library;
            this.assets = Collections.unmodifiableList(assets);
            this.preserve = Collections.unmodifiableList(preserve);
            this.purge = Collections.unmodifiableList(purge);
            this.preInstall = Collections.unmodifiableList(preInstall);
            this.postInstall = Collections.unmodifiableList(postInstall);
            this.preUninstall = Collections.unmodifiableList(preUninstall);
            this.postUninstall = Collections.unmodifiableList(postUninstall);
        }
    }

    /** An asset: of type "self", "zip", "mcmod", "mcpack", "mcaddon" or "mcworld". */
    public static final class Asset {
        public final String type;

        public final List<String> urls;

        /** The file of the archive of the package that is the archive of the asset (an embedded asset), or null. */
        public final String src;

        public final List<Place> place;

        Asset(String type, List<String> urls, String src, List<Place> place) {
            this.type = type;
            this.urls = Collections.unmodifiableList(urls);
            this.src = src;
            this.place = Collections.unmodifiableList(place);
        }
    }

    /** A member of {@code place} (protocol/lip.toml.5.scd, "Places"). */
    public static final class Place {
        /** The form of a place: by its src. */
        public enum Form { FILE, DIRECTORY, GLOB }

        public final String src, dest;

        public final Form form;

        Place(String src, String dest) {
            this.src = src;
            this.dest = dest;
            form = Glob.hasMeta(src) ? Form.GLOB : src.isEmpty() || src.endsWith("/") ? Form.DIRECTORY : Form.FILE;
        }
    }
}
