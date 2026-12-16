// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import java.util.Collection;
import java.util.List;
import java.util.Map;
import java.util.Set;

/** What the catalogue holds (prot/lip-catalog.7.scd, "Members"), and what a launcher derives from it. */
public final class CatalogModels {
    private CatalogModels() { throw new UnsupportedOperationException(); }

    public static final class Package {
        private Package() { throw new UnsupportedOperationException(); }

        public String identifier() { throw new UnsupportedOperationException(); }

        public String name() { throw new UnsupportedOperationException(); }

        /** The listing's description (what the list shows and the search reads): the catalogue index's, else the detail's. */
        public String description() { throw new UnsupportedOperationException(); }

        /** The detail's whole description (the package page), else the listing's. */
        public String fullDescription() { throw new UnsupportedOperationException(); }

        /** The GitHub owner, the same as {@link #owner}. */
        public String author() { throw new UnsupportedOperationException(); }

        /** The owner of the repository: the author, at https://github.com/&lt;owner&gt;. */
        public String owner() { throw new UnsupportedOperationException(); }

        public List<String> tags() { throw new UnsupportedOperationException(); }

        public String avatarUrl() { throw new UnsupportedOperationException(); }

        public String projectUrl() { throw new UnsupportedOperationException(); }

        public String license() { throw new UnsupportedOperationException(); }

        public String licenseFamily() { throw new UnsupportedOperationException(); }

        /** Stars as the catalogue counts them ({@code Popularity#count}); 0 when unknown. */
        public double stars() { throw new UnsupportedOperationException(); }

        /** Downloads as the catalogue counts them ({@code Popularity#count}); 0 when unknown. */
        public long downloads() { throw new UnsupportedOperationException(); }

        /**
         * The share of the whole catalogue index ranked above this package ({@code Popularity}): 0 is the most
         * popular; 1 when unknown (a package fetched on its own).
         */
        public double percentile() { throw new UnsupportedOperationException(); }

        /** The heat value shown with a flame ({@code Popularity}); -1 when unknown. */
        public long heat() { throw new UnsupportedOperationException(); }

        public String updated() { throw new UnsupportedOperationException(); }

        /** {@link #updated} in epoch milliseconds; 0 when unknown. */
        public long updatedMs() { throw new UnsupportedOperationException(); }

        /** When the repository was created, as the catalogue writes it; "" when unknown. */
        public String created() { throw new UnsupportedOperationException(); }

        /** {@link #created} in epoch milliseconds; 0 when unknown. */
        public long createdMs() { throw new UnsupportedOperationException(); }

        /** The sides that entries of the latest version run on, as the catalogue lists them ({@code side}). */
        public List<String> side() { throw new UnsupportedOperationException(); }

        /** The platforms that entries of the latest version run on, as the catalogue lists them ({@code platform}). */
        public List<String> platform() { throw new UnsupportedOperationException(); }

        /** The catalogue's game versions of the client (e.g. "1.26.60"), newest first: {@code games.client}; none when unknown. */
        public List<String> gameVersions() { throw new UnsupportedOperationException(); }

        /** What the latest version depends on, by bare id as the catalogue names it (ranges joined by " || "). */
        public Map<String, String> deps() { throw new UnsupportedOperationException(); }

        public List<String> versions() { throw new UnsupportedOperationException(); }

        public List<String> llRanges() { throw new UnsupportedOperationException(); }

        public String preferredVariant() { throw new UnsupportedOperationException(); }

        /** The client variants for the platform of the instances, the preferred one first. */
        public List<Variant> variants() { throw new UnsupportedOperationException(); }

        public List<PackageFile> files() { throw new UnsupportedOperationException(); }

        /**
         * Whether the latest version is a modpack: its {@code kinds} has "modpack" (prot/lip-catalog.7.scd, "Members"), as the
         * catalogue index lists it, else as its file of the catalogue does.
         */
        public boolean modpack() { throw new UnsupportedOperationException(); }

        /**
         * What the latest version installs, as the catalogue's {@code kinds} say: "modpack" alone, else any of "mod",
         * "addon", "world" and "library"; without them ["modpack"] for a modpack, else ["mod"]. "library" is added
         * when the package declares {@code @library = "*"}, explicitly or implicitly
         * ({@link org.levimc.lip.ids.Dependency#declaresLibrary}).
         */
        public List<String> kinds() { throw new UnsupportedOperationException(); }

        public Variant defaultVariant() { throw new UnsupportedOperationException(); }

        public Variant findVariant(String key) { throw new UnsupportedOperationException(); }

        public Availability availability(String rid) { throw new UnsupportedOperationException(); }

        /** The owner's GitHub page. */
        public String ownerUrl() { throw new UnsupportedOperationException(); }
    }

    /**
     * A file of the catalogue (levimc.org/api/v5/mods/&lt;id&gt;/index.json), bound by Gson, as the file has it: the
     * catalogue has already folded the legacy client variants of a version read from a tooth.json
     * (prot/lip-catalog.7.scd, "Legacy client variants").
     */
    public static final class Detail {
        public Detail() { throw new UnsupportedOperationException(); }

        /** An entry of a variant: its side ("server" or "client"), platform (a RID) and dependencies. */
        public static final class Entry {
            public Entry() { throw new UnsupportedOperationException(); }

            public String side() { throw new UnsupportedOperationException(); }

            public String platform() { throw new UnsupportedOperationException(); }

            public Map<String, String> deps() { throw new UnsupportedOperationException(); }
        }

        /**
         * The versions of the game ("major.minor.patch", newest first) that a mod or a version runs on, per side, as
         * the catalogue derives them along the dependencies; a side is absent when unknown.
         */
        public static final class Games {
            public Games() { throw new UnsupportedOperationException(); }

            public List<String> server() { throw new UnsupportedOperationException(); }

            public List<String> client() { throw new UnsupportedOperationException(); }
        }

        /**
         * The builds of the game that a version runs on, per side, as the catalogue derives them ("1.26.60.05"); only
         * {@code client} of the file of LeviLamina is read, for the loader list ({@link LoaderDb#fromDetail}).
         */
        public static final class Builds {
            public Builds() { throw new UnsupportedOperationException(); }

            public List<String> client() { throw new UnsupportedOperationException(); }
        }

        public static final class Version {
            public Version() { throw new UnsupportedOperationException(); }

            public String version() { throw new UnsupportedOperationException(); }

            /** The catalogue's games of this version; null when the catalogue gives none. */
            public Detail.Games games() { throw new UnsupportedOperationException(); }

            /** The catalogue's builds of this version; null when the catalogue gives none. */
            public Detail.Builds builds() { throw new UnsupportedOperationException(); }

            /** 4 for a version read from a lip.toml; null for one read from a tooth.json (format 3 and older). */
            public Integer format() { throw new UnsupportedOperationException(); }

            /** Variant name ("" is the default variant) to its entries, in the document's order. */
            public Map<String, List<Detail.Entry>> variants() { throw new UnsupportedOperationException(); }
        }

        /** The version, and the variant of it, that the catalogue offers. */
        public static final class Latest {
            public Latest() { throw new UnsupportedOperationException(); }

            public String version() { throw new UnsupportedOperationException(); }

            public String variant() { throw new UnsupportedOperationException(); }
        }

        /** A dependency as the catalogue names it; url is set when it has a page. */
        public static final class Ref {
            public Ref() { throw new UnsupportedOperationException(); }

            public String id() { throw new UnsupportedOperationException(); }

            public String url() { throw new UnsupportedOperationException(); }
        }

        public static final class Readme {
            public Readme() { throw new UnsupportedOperationException(); }

            public String file() { throw new UnsupportedOperationException(); }

            public String lang() { throw new UnsupportedOperationException(); }

            public String text() { throw new UnsupportedOperationException(); }
        }

        public String id() { throw new UnsupportedOperationException(); }

        public String name() { throw new UnsupportedOperationException(); }

        public String description() { throw new UnsupportedOperationException(); }

        public String owner() { throw new UnsupportedOperationException(); }

        public String logo() { throw new UnsupportedOperationException(); }

        public String repository() { throw new UnsupportedOperationException(); }

        public String license() { throw new UnsupportedOperationException(); }

        public String updated() { throw new UnsupportedOperationException(); }

        public String created() { throw new UnsupportedOperationException(); }

        public double stars() { throw new UnsupportedOperationException(); }

        public double downloads() { throw new UnsupportedOperationException(); }

        public List<String> tags() { throw new UnsupportedOperationException(); }

        /** The sides that entries of the latest version run on ("server", "client"). */
        public List<String> side() { throw new UnsupportedOperationException(); }

        /** The platforms that entries of the latest version run on (RIDs). */
        public List<String> platform() { throw new UnsupportedOperationException(); }

        /** What the latest version installs: "modpack" alone, or any of "mod", "addon", "world" and "library". */
        public List<String> kinds() { throw new UnsupportedOperationException(); }

        /** The catalogue's games of the mod (over its versions); null when the catalogue gives none. */
        public Detail.Games games() { throw new UnsupportedOperationException(); }

        public Detail.Latest latest() { throw new UnsupportedOperationException(); }

        /** Lower-case bare id to the dependency. */
        public Map<String, Detail.Ref> dependencies() { throw new UnsupportedOperationException(); }

        /** Newest first. */
        public List<Detail.Version> versions() { throw new UnsupportedOperationException(); }

        public List<Detail.Readme> readmes() { throw new UnsupportedOperationException(); }

        /** Not in the document: the description the catalogue index lists. */
        public String catalogDescription() { throw new UnsupportedOperationException(); }

        /** Not in the document: the package's percentile over the catalogue index ({@code Popularity}); null when unknown. */
        public Double catalogPercentile() { throw new UnsupportedOperationException(); }

        /** Not in the document: the package's heat value over the catalogue index ({@code Popularity}); null when unknown. */
        public Long catalogHeat() { throw new UnsupportedOperationException(); }

        /** Not in the document: whether the kinds of the catalogue index make the package a modpack; null when it was not listed. */
        public Boolean catalogModpack() { throw new UnsupportedOperationException(); }

        public static Detail parse(String json) { throw new UnsupportedOperationException(); }
    }

    /** A README of a package: its file name, its language (a BCP 47 tag, "" when none) and its text. */
    public static final class ReadmeEntry {
        private ReadmeEntry() { throw new UnsupportedOperationException(); }

        public String file() { throw new UnsupportedOperationException(); }

        public String lang() { throw new UnsupportedOperationException(); }

        public String text() { throw new UnsupportedOperationException(); }

        /**
         * The README to show in an interface whose language is language ("en", "zh-Hans" or "zh-Hant"), as levimc.org
         * picks it: the one in that language (ASCII case-insensitively); for Chinese, else the one in the other script,
         * else any other Chinese one; else the first. Null when there is none.
         */
        public static ReadmeEntry pick(List<ReadmeEntry> readmes, String language) { throw new UnsupportedOperationException(); }
    }

    public static final class PackageFile {
        private PackageFile() { throw new UnsupportedOperationException(); }

        public String version() { throw new UnsupportedOperationException(); }

        public Map<String, String> dependencies() { throw new UnsupportedOperationException(); }

        public List<String> llRanges() { throw new UnsupportedOperationException(); }

        /**
         * The ranges of its game dependency: the client game {@code github.com/LiteLDev/minecraft}, a virtual dependency
         * the game of the instance satisfies (prot/lip-package.7.scd, "The client game"). Empty when it names none.
         */
        public List<String> gameRanges() { throw new UnsupportedOperationException(); }

        /**
         * The catalogue's games of the client for this version ("major.minor.patch"), derived along its dependencies;
         * null when the catalogue gives none, and then its own ranges decide ({@code Versions#runsOn}).
         */
        public List<String> catalogGames() { throw new UnsupportedOperationException(); }

        public boolean lipManifest() { throw new UnsupportedOperationException(); }

        /** Its dependencies on packages to install: neither LeviLamina nor the client game. */
        public Map<String, String> otherDependencies() { throw new UnsupportedOperationException(); }

        /** Whether the version is a modpack: its deps have the fake dependency "@modpack" (prot/lip-package.7.scd, "Dependency kinds"). */
        public boolean modpack() { throw new UnsupportedOperationException(); }

        /**
         * Whether {@link #llRanges} and {@link #gameRanges} are inherited along its dependencies, as it declares none
         * of its own (prot/lip-catalog.7.scd, "Compatibility of the client"; {@code Catalog.Index#build}).
         */
        public boolean inherited() { throw new UnsupportedOperationException(); }

        public static PackageFile of(String version, Map<String, String> dependencies, String... platforms) { throw new UnsupportedOperationException(); }

        /** A file with the catalogue's games of the client (null when unknown). */
        public static PackageFile of(String version, Map<String, String> dependencies, List<String> catalogGames, String... platforms) { throw new UnsupportedOperationException(); }

        public Set<String> platforms() { throw new UnsupportedOperationException(); }

        public Availability availability(String rid) { throw new UnsupportedOperationException(); }
    }

    public static final class Variant {
        public String key() { throw new UnsupportedOperationException(); }

        public String packageIdentifier() { throw new UnsupportedOperationException(); }

        public List<String> versions() { throw new UnsupportedOperationException(); }

        public List<String> llRanges() { throw new UnsupportedOperationException(); }

        public List<PackageFile> files() { throw new UnsupportedOperationException(); }

        public Variant(String key, String packageIdentifier, List<PackageFile> files) { throw new UnsupportedOperationException(); }

        public PackageFile findFile(String version) { throw new UnsupportedOperationException(); }

        public Availability availability(String rid) { throw new UnsupportedOperationException(); }

        /** The files, the newest first by SemVer precedence (prot/lip-catalog.7.scd, "Installing from the catalogue"). */
        public List<PackageFile> sortedFiles() { throw new UnsupportedOperationException(); }
    }

    /**
     * Version helpers of the catalogue: the game condition of a file and the catalogue's loader ranges; the helpers of
     * any version are {@code org.levimc.lip.versions.Versions}.
     */
    public static final class Versions {
        private Versions() { throw new UnsupportedOperationException(); }

        /**
         * Whether the game version {@code game} ("1.21.132.1", or a game of the loader list "1.21.132.01") satisfies one of the
         * ranges of a game dependency ({@link PackageFile#gameRanges}); true when there are none (any game does).
         */
        public static boolean gameCompatible(String game, List<String> gameRanges) { throw new UnsupportedOperationException(); }

        /** The games of the loader list db that a file supports: those LeviLamina ranges allow, that its game condition allows. */
        public static List<String> supportedGameVersionsOf(PackageFile f, LoaderDb db) { throw new UnsupportedOperationException(); }

        public static String pickTargetVersion(List<String> versions) { throw new UnsupportedOperationException(); }

        /** Whether target names another version than modVersion (an update is possible). */
        public static boolean canUpdate(String modVersion, String target) { throw new UnsupportedOperationException(); }
    }

    public enum Availability {
        AVAILABLE,
        UNKNOWN,
        UNAVAILABLE;

        public static Availability best(Availability a, Availability b) { throw new UnsupportedOperationException(); }

        public static Availability of(Collection<String> platforms, String rid) { throw new UnsupportedOperationException(); }
    }

    public static final class InstallState {
        static {
            if (true) throw new UnsupportedOperationException();
        }

        public static final InstallState NOT_INSTALLED;

        public boolean installed() { throw new UnsupportedOperationException(); }

        public boolean explicit() { throw new UnsupportedOperationException(); }

        public String installedVersion() { throw new UnsupportedOperationException(); }

        public String error() { throw new UnsupportedOperationException(); }

        public InstallState(boolean installed, boolean explicit, String installedVersion, String error) { throw new UnsupportedOperationException(); }

        public static InstallState installed(boolean explicit, String version) { throw new UnsupportedOperationException(); }

        public static InstallState failed(String code) { throw new UnsupportedOperationException(); }
    }

    /** The fake dependency that marks a modpack, and its only value (prot/lip-package.7.scd, "Dependency kinds"). */
    public static final String MODPACK_KEY = "@modpack";

    /** The fake dependency that marks a modpack, and its only value (prot/lip-package.7.scd, "Dependency kinds"). */
    public static final String MODPACK_RANGE = "*";

    /** The kind of a modpack in {@code kinds} (prot/lip-catalog.7.scd, "Members"). */
    public static final String KIND_MODPACK = "modpack";

    /** The kind of a prerequisite library in {@code kinds}, which a package marks with {@code @library}. */
    public static final String KIND_LIBRARY = "library";

    /** Whether {@code kinds} makes a mod a modpack: it has "modpack" (prot/lip-catalog.7.scd, "Members"). */
    public static boolean isModpack(Collection<String> kinds) { throw new UnsupportedOperationException(); }

    /** Whether a key of "deps" is a fake dependency, which names no package: it starts with "@" ({@code @modpack}). */
    public static boolean isFakeDependency(String key) { throw new UnsupportedOperationException(); }
}
