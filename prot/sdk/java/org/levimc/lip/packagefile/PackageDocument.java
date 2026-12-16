// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;
import java.util.List;
import java.util.Map;

/**
 * A package file read and validated (prot/lip.toml.5.scd, prot/lip.schema.toml), its templates rendered: from a
 * {@code lip.toml} or derived from a {@code tooth.json} ({@link PackageFileParser}). Members that the protocol does not
 * describe are kept in {@link #json} and otherwise ignored. Immutable.
 */
public final class PackageDocument {
    private PackageDocument() { throw new UnsupportedOperationException(); }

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

    /**
     * The entry of the variant {@code variant} ("" for the default one) for the environment (side, platform), or
     * null when it has none (prot/lip-package.7.scd, "Resolution").
     */
    public Entry entry(String variant, String side, String platform) { throw new UnsupportedOperationException(); }

    /** An entry of a variant. */
    public static final class Entry {
        private Entry() { throw new UnsupportedOperationException(); }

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
    }

    /** An asset: of type "self", "zip", "mcmod", "mcpack", "mcaddon" or "mcworld". */
    public static final class Asset {
        private Asset() { throw new UnsupportedOperationException(); }

        public final String type;

        public final List<String> urls;

        /** The file of the archive of the package that is the archive of the asset (an embedded asset), or null. */
        public final String src;

        public final List<Place> place;
    }

    /** A member of {@code place} (prot/lip.toml.5.scd, "Places"). */
    public static final class Place {
        private Place() { throw new UnsupportedOperationException(); }

        /** The form of a place: by its src. */
        public enum Form {
            FILE, DIRECTORY, GLOB;
        }

        public final String src, dest;

        public final Form form;
    }
}
