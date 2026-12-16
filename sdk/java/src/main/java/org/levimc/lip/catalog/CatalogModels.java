package org.levimc.lip.catalog;

import org.levimc.lip.engine.ClientGame;
import org.levimc.lip.engine.GameDependency;
import org.levimc.lip.engine.SemVer;
import org.levimc.lip.engine.Source;

import java.math.BigInteger;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** What the catalogue holds (lip-catalog(7), "Members"), and what a launcher derives from it. */
public final class CatalogModels {
    private CatalogModels() {
    }

    public final static class Package {
        final String identifier;
        public String identifier() {
            return identifier;
        }
        final String name;
        public String name() {
            return name;
        }
        final String description;
        /** The listing's description (what the list shows and the search reads): the catalogue index's, else the detail's. */
        public String description() {
            return description;
        }
        final String fullDescription;
        /** The detail's whole description (the package page), else the listing's. */
        public String fullDescription() {
            return fullDescription;
        }
        final String author;
        /** The GitHub owner, the same as {@link #owner}. */
        public String author() {
            return author;
        }
        final String owner;
        /** The owner of the repository: the author, at https://github.com/&lt;owner&gt;. */
        public String owner() {
            return owner;
        }
        final List<String> tags;
        public List<String> tags() {
            return tags;
        }
        final String avatarUrl;
        public String avatarUrl() {
            return avatarUrl;
        }
        final String projectUrl;
        public String projectUrl() {
            return projectUrl;
        }
        final String license;
        public String license() {
            return license;
        }
        final String licenseFamily;
        public String licenseFamily() {
            return licenseFamily;
        }
        final double stars;
        /** Stars as the catalogue counts them ({@link Popularity#count}); 0 when unknown. */
        public double stars() {
            return stars;
        }
        final long downloads;
        /** Downloads as the catalogue counts them ({@link Popularity#count}); 0 when unknown. */
        public long downloads() {
            return downloads;
        }
        final double percentile;
        /**
         * The share of the whole catalogue index ranked above this package ({@link Popularity}): 0 is the most
         * popular; 1 when unknown (a package fetched on its own).
         */
        public double percentile() {
            return percentile;
        }
        final long heat;
        /** The heat value shown with a flame ({@link Popularity}); -1 when unknown. */
        public long heat() {
            return heat;
        }
        final String updated;
        public String updated() {
            return updated;
        }
        final long updatedMs;
        /** {@link #updated} in epoch milliseconds; 0 when unknown. */
        public long updatedMs() {
            return updatedMs;
        }
        final String created;
        /** When the repository was created, as the catalogue writes it; "" when unknown. */
        public String created() {
            return created;
        }
        final long createdMs;
        /** {@link #created} in epoch milliseconds; 0 when unknown. */
        public long createdMs() {
            return createdMs;
        }
        final List<String> side;
        /** The sides that entries of the latest version run on, as the catalogue lists them ({@code side}). */
        public List<String> side() {
            return side;
        }
        final List<String> platform;
        /** The platforms that entries of the latest version run on, as the catalogue lists them ({@code platform}). */
        public List<String> platform() {
            return platform;
        }
        final List<String> gameVersions;
        /** The catalogue's game versions of the client (e.g. "1.26.60"), newest first: {@code games.client}; none when unknown. */
        public List<String> gameVersions() {
            return gameVersions;
        }
        final Map<String, String> deps;
        /** What the latest version depends on, by bare id as the catalogue names it (ranges joined by " || "). */
        public Map<String, String> deps() {
            return deps;
        }
        final List<String> versions;
        public List<String> versions() {
            return versions;
        }
        final List<String> llRanges;
        public List<String> llRanges() {
            return llRanges;
        }
        final String preferredVariant;
        public String preferredVariant() {
            return preferredVariant;
        }
        final List<CatalogModels.Variant> variants;
        /** The client variants for the platform of the instances, the preferred one first. */
        public List<CatalogModels.Variant> variants() {
            return variants;
        }
        final List<CatalogModels.PackageFile> files;
        public List<CatalogModels.PackageFile> files() {
            return files;
        }
        final boolean modpack;
        /**
         * Whether the latest version is a modpack: its {@code kinds} has "modpack" (lip-catalog(7), "Members"), as the
         * catalogue index lists it, else as its file of the catalogue does.
         */
        public boolean modpack() {
            return modpack;
        }
        final List<String> kinds;
        /**
         * What the latest version installs, as the catalogue's {@code kinds} say: "modpack" alone, else any of "mod",
         * "addon", "world" and "library"; without them ["modpack"] for a modpack, else ["mod"]. "library" is added
         * when the package declares {@code @library = "*"}, explicitly or implicitly
         * ({@link org.levimc.lip.ids.Dependency#declaresLibrary}).
         */
        public List<String> kinds() {
            return kinds;
        }

        Package(Detail d, String identifier, String name, String description, String author, String license,
            Map<String, String> deps, CatalogModels.Variant preferred, List<CatalogModels.Variant> variants) {
            this.identifier = identifier;
            this.name = name;
            this.description = description;
            String full = CatalogStrings.trim(d.description);
            this.fullDescription = full.isEmpty() ? description : full;
            this.author = author;
            this.owner = author;
            this.tags = Collections.unmodifiableList(new ArrayList<>(Detail.list(d.tags)));
            this.avatarUrl = Catalog.Index.normalizeHttpUrl(d.logo);
            String project = Catalog.Index.normalizeHttpUrl(d.repository);
            this.projectUrl = project.isEmpty() ? Catalog.Index.inferProjectUrl(identifier) : project;
            this.license = license;
            this.licenseFamily = CatalogFacets.licenseFamily(license);
            this.stars = Popularity.count(d.stars);
            this.downloads = (long) Popularity.count(d.downloads);
            this.percentile = d.catalogPercentile != null ? d.catalogPercentile : 1.0;
            this.heat = d.catalogHeat != null ? d.catalogHeat : -1;
            this.updated = CatalogStrings.trim(d.updated);
            this.updatedMs = Catalog.Search.updatedTime(updated);
            this.created = CatalogStrings.trim(d.created);
            this.createdMs = Catalog.Search.updatedTime(d.created);
            this.side = strings(d.side);
            this.platform = strings(d.platform);
            List<String> client = Detail.Games.client(d.games);
            this.gameVersions = client != null ? client : Collections.<String>emptyList();
            this.deps = Collections.unmodifiableMap(deps);
            this.versions = preferred.versions;
            this.llRanges = preferred.llRanges;
            this.preferredVariant = preferred.key;
            this.variants = Collections.unmodifiableList(new ArrayList<>(variants));
            this.files = preferred.files;
            this.modpack = d.catalogModpack != null ? d.catalogModpack : isModpack(d.kinds);
            List<String> kinds = new ArrayList<>();
            if (modpack) {
                kinds.add(KIND_MODPACK);
            } else {
                for (String k : strings(d.kinds)) if ("mod".equals(k) || "addon".equals(k) || "world".equals(k) || KIND_LIBRARY.equals(k)) kinds.add(k);
                if (kinds.isEmpty()) kinds.add("mod");
                if (!kinds.contains(KIND_LIBRARY) && Catalog.Index.declaresLibrary(d, identifier)) {
                    kinds.add(KIND_LIBRARY);
                }
            }
            this.kinds = Collections.unmodifiableList(kinds);
        }

        /** The non-empty strings of a list, trimmed, each once. */
        private static List<String> strings(List<String> values) {
            Set<String> out = new LinkedHashSet<>();
            for (String v : Detail.list(values)) {
                String t = CatalogStrings.trim(v);
                if (!t.isEmpty()) out.add(t);
            }
            return Collections.unmodifiableList(new ArrayList<>(out));
        }

        /** p with other variants (its preferred one among them, by key). */
        private Package(Package p, List<CatalogModels.Variant> variants) {
            this.identifier = p.identifier;
            this.name = p.name;
            this.description = p.description;
            this.fullDescription = p.fullDescription;
            this.author = p.author;
            this.owner = p.owner;
            this.tags = p.tags;
            this.avatarUrl = p.avatarUrl;
            this.projectUrl = p.projectUrl;
            this.license = p.license;
            this.licenseFamily = p.licenseFamily;
            this.stars = p.stars;
            this.downloads = p.downloads;
            this.percentile = p.percentile;
            this.heat = p.heat;
            this.updated = p.updated;
            this.updatedMs = p.updatedMs;
            this.created = p.created;
            this.createdMs = p.createdMs;
            this.side = p.side;
            this.platform = p.platform;
            this.gameVersions = p.gameVersions;
            this.deps = p.deps;
            this.preferredVariant = p.preferredVariant;
            this.variants = Collections.unmodifiableList(new ArrayList<>(variants));
            this.modpack = p.modpack;
            this.kinds = p.kinds;
            CatalogModels.Variant preferred = null;
            for (CatalogModels.Variant v : variants) if (v.key.equals(p.preferredVariant)) preferred = v;
            if (preferred == null) preferred = variants.get(0);
            this.versions = preferred.versions;
            this.llRanges = preferred.llRanges;
            this.files = preferred.files;
        }

        Package withVariants(List<CatalogModels.Variant> variants) {
            return new Package(this, variants);
        }

        boolean matchesGames(Collection<String> games) {
            for (Variant variant : variants) {
                for (PackageFile file : variant.files) {
                    if (!file.platformSpecificGames || !file.llRanges.isEmpty()
                            || file.gameRanges.isEmpty() && !file.otherDependencies.isEmpty()) continue;
                    for (String game : games) if (Versions.runsOn(file, game)) return true;
                }
            }
            return gameVersions.isEmpty() || !Collections.disjoint(games, gameVersions);
        }

        public CatalogModels.Variant defaultVariant() {
            CatalogModels.Variant pref = findVariant(preferredVariant);
            return pref != null ? pref : variants.isEmpty() ? null : variants.get(0);
        }

        public CatalogModels.Variant findVariant(String key) {
            for (CatalogModels.Variant v : variants) {
                if (v.key.equals(CatalogStrings.trim(key))) {
                    return v;
                }
            }
            return null;
        }

        public CatalogModels.Availability availability(String rid) {
            CatalogModels.Availability best = null;
            for (CatalogModels.Variant v : variants) {
                best = CatalogModels.Availability.best(best, v.availability(rid));
            }
            return best == null ? CatalogModels.Availability.UNKNOWN : best;
        }

        /** The owner's GitHub page. */
        public String ownerUrl() {
            return "https://github.com/" + author.trim();
        }

        @Override
        public String toString() {
            return "Package{" + identifier + "}";
        }
    }

    /**
     * A file of the catalogue (levimc.org/api/v5/mods/&lt;id&gt;/index.json), bound by Gson, as the file has it: the
     * catalogue has already folded the legacy client variants of a version read from a tooth.json
     * (lip-catalog(7), "Legacy client variants").
     */
    public final static class Detail {
        /** An entry of a variant: its side ("server" or "client"), platform (a RID) and dependencies. */
        public static final class Entry {
            String side;
            public String side() {
                return side;
            }
            String platform;
            public String platform() {
                return platform;
            }
            Map<String, String> deps;
            public Map<String, String> deps() {
                return deps;
            }
        }

        /**
         * The versions of the game ("major.minor.patch", newest first) that a mod or a version runs on, per side, as
         * the catalogue derives them along the dependencies; a side is absent when unknown.
         */
        public static final class Games {
            List<String> server;
            public List<String> server() {
                return server;
            }
            List<String> client;
            public List<String> client() {
                return client;
            }

            /** The client's versions, trimmed and without empty ones; null when unknown (absent, or listing none). */
            static List<String> client(Games g) {
                if (g == null || g.client == null) return null;
                List<String> out = new ArrayList<>();
                for (String v : g.client) {
                    String t = CatalogStrings.trim(v);
                    if (!t.isEmpty() && !out.contains(t)) out.add(t);
                }
                return out.isEmpty() ? null : Collections.unmodifiableList(out);
            }
        }

        /**
         * The builds of the game that a version runs on, per side, as the catalogue derives them ("1.26.60.05"); only
         * {@code client} of the file of LeviLamina is read, for the loader list ({@link LoaderDb#fromDetail}).
         */
        public static final class Builds {
            List<String> client;
            public List<String> client() {
                return client;
            }
        }

        public static final class Version {
            String version;
            public String version() {
                return version;
            }
            Games games;
            /** The catalogue's games of this version; null when the catalogue gives none. */
            public Games games() {
                return games;
            }
            Builds builds;
            /** The catalogue's builds of this version; null when the catalogue gives none. */
            public Builds builds() {
                return builds;
            }
            Integer format;
            /** 4 for a version read from a lip.toml; null for one read from a tooth.json (format 3 and older). */
            public Integer format() {
                return format;
            }
            Map<String, List<Entry>> variants;
            /** Variant name ("" is the default variant) to its entries, in the document's order. */
            public Map<String, List<Entry>> variants() {
                return variants;
            }
        }

        /** The version, and the variant of it, that the catalogue offers. */
        public static final class Latest {
            String version;
            public String version() {
                return version;
            }
            String variant;
            public String variant() {
                return variant;
            }
        }

        /** A dependency as the catalogue names it; url is set when it has a page. */
        public static final class Ref {
            String id;
            public String id() {
                return id;
            }
            String url;
            public String url() {
                return url;
            }
        }

        public static final class Readme {
            String file;
            public String file() {
                return file;
            }
            String lang;
            public String lang() {
                return lang;
            }
            String text;
            public String text() {
                return text;
            }
        }

        String id;
        public String id() {
            return id;
        }
        String name;
        public String name() {
            return name;
        }
        String description;
        public String description() {
            return description;
        }
        String owner;
        public String owner() {
            return owner;
        }
        String logo;
        public String logo() {
            return logo;
        }
        String repository;
        public String repository() {
            return repository;
        }
        String license;
        public String license() {
            return license;
        }
        String updated;
        public String updated() {
            return updated;
        }
        String created;
        public String created() {
            return created;
        }
        double stars;
        public double stars() {
            return stars;
        }
        double downloads;
        public double downloads() {
            return downloads;
        }
        List<String> tags;
        public List<String> tags() {
            return tags;
        }
        List<String> side;
        /** The sides that entries of the latest version run on ("server", "client"). */
        public List<String> side() {
            return side;
        }
        List<String> platform;
        /** The platforms that entries of the latest version run on (RIDs). */
        public List<String> platform() {
            return platform;
        }
        List<String> kinds;
        /** What the latest version installs: "modpack" alone, or any of "mod", "addon", "world" and "library". */
        public List<String> kinds() {
            return kinds;
        }
        Games games;
        /** The catalogue's games of the mod (over its versions); null when the catalogue gives none. */
        public Games games() {
            return games;
        }
        Latest latest;
        public Latest latest() {
            return latest;
        }
        Map<String, Ref> dependencies;
        /** Lower-case bare id to the dependency. */
        public Map<String, Ref> dependencies() {
            return dependencies;
        }
        List<Version> versions;
        /** Newest first. */
        public List<Version> versions() {
            return versions;
        }
        List<Readme> readmes;
        public List<Readme> readmes() {
            return readmes;
        }
        String catalogDescription;
        /** Not in the document: the description the catalogue index lists. */
        public String catalogDescription() {
            return catalogDescription;
        }
        Double catalogPercentile;
        /** Not in the document: the package's percentile over the catalogue index ({@link Popularity}); null when unknown. */
        public Double catalogPercentile() {
            return catalogPercentile;
        }
        Long catalogHeat;
        /** Not in the document: the package's heat value over the catalogue index ({@link Popularity}); null when unknown. */
        public Long catalogHeat() {
            return catalogHeat;
        }
        Boolean catalogModpack;
        /** Not in the document: whether the kinds of the catalogue index make the package a modpack; null when it was not listed. */
        public Boolean catalogModpack() {
            return catalogModpack;
        }

        public static Detail parse(String json) {
            try {
                Detail d = Catalog.GSON.fromJson(json, Detail.class);
                if (d == null) {
                    d = new Detail();
                }
                if (d.id == null) {
                    d.id = "";
                }
                return d;
            } catch (RuntimeException e) {
                throw new IllegalArgumentException("invalid catalogue document: " + e.getMessage(), e);
            }
        }

        static <T> List<T> list(List<T> l) {
            return l == null ? Collections.emptyList() : l;
        }
    }

    /** A README of a package: its file name, its language (a BCP 47 tag, "" when none) and its text. */
    public static final class ReadmeEntry {
        final String file;
        public String file() {
            return file;
        }
        final String lang;
        public String lang() {
            return lang;
        }
        final String text;
        public String text() {
            return text;
        }

        public ReadmeEntry(String file, String lang, String text) {
            this.file = file == null ? "" : file;
            this.lang = lang == null ? "" : lang;
            this.text = text == null ? "" : text;
        }

        /**
         * The README to show in an interface whose language is language ("en", "zh-Hans" or "zh-Hant"), as levimc.org
         * picks it: the one in that language (ASCII case-insensitively); for Chinese, else the one in the other script,
         * else any other Chinese one; else the first. Null when there is none.
         */
        public static ReadmeEntry pick(List<ReadmeEntry> readmes, String language) {
            if (readmes == null || readmes.isEmpty()) return null;
            String lang = language == null ? "" : language;
            String[] wanted = "zh-Hans".equals(lang) ? new String[]{"zh-Hans", "zh-Hant"}
                    : "zh-Hant".equals(lang) ? new String[]{"zh-Hant", "zh-Hans"} : new String[]{lang};
            for (String w : wanted) {
                for (ReadmeEntry r : readmes) if (r != null && CatalogStrings.asciiEqualsIgnoreCase(r.lang, w)) return r;
            }
            if (lang.startsWith("zh")) {
                for (ReadmeEntry r : readmes) if (r != null && chinese(r.lang)) return r;
            }
            for (ReadmeEntry r : readmes) if (r != null) return r;
            return null;
        }

        private static boolean chinese(String lang) {
            if (lang == null) return false;
            String l = CatalogStrings.asciiLower(lang);
            return l.equals("zh") || l.startsWith("zh-") || l.startsWith("zh_");
        }
    }

    /** The fake dependency that marks a modpack, and its only value (lip-package(7), "Dependency kinds"). */
    public static final String MODPACK_KEY = "@modpack", MODPACK_RANGE = "*";

    /** The kind of a modpack in {@code kinds} (lip-catalog(7), "Members"). */
    public static final String KIND_MODPACK = "modpack";

    /** The kind of a prerequisite library in {@code kinds}, which a package marks with {@code @library}. */
    public static final String KIND_LIBRARY = "library";

    /** Whether {@code kinds} makes a mod a modpack: it has "modpack" (lip-catalog(7), "Members"). */
    public static boolean isModpack(Collection<String> kinds) {
        return kinds != null && kinds.contains(KIND_MODPACK);
    }

    /** Whether a key of "deps" is a fake dependency, which names no package: it starts with "@" ({@code @modpack}). */
    public static boolean isFakeDependency(String key) {
        return key != null && key.trim().startsWith("@");
    }

    public final static class PackageFile {
        final String version;
        public String version() {
            return version;
        }
        final Map<String, String> dependencies;
        public Map<String, String> dependencies() {
            return dependencies;
        }
        final List<String> llRanges;
        public List<String> llRanges() {
            return llRanges;
        }
        final List<String> gameRanges;
        /**
         * The ranges of its game dependency: the client game {@code github.com/LiteLDev/minecraft}, a virtual package
         * the game of the instance satisfies (lip-package(7), "The client game"). Empty when it names none.
         */
        public List<String> gameRanges() {
            return gameRanges;
        }
        final List<String> catalogGames;
        /**
         * The catalogue's games of the client for this version ("major.minor.patch"), derived along its dependencies;
         * null when the catalogue gives none, and then its own ranges decide ({@link Versions#runsOn}).
         */
        public List<String> catalogGames() {
            return catalogGames;
        }
        final boolean platformSpecificGames;
        final boolean lipManifest;
        public boolean lipManifest() {
            return lipManifest;
        }
        final Map<String, String> otherDependencies;
        /** Its dependencies on packages to install: neither LeviLamina nor the client game. */
        public Map<String, String> otherDependencies() {
            return otherDependencies;
        }
        final boolean modpack;
        /** Whether the version is a modpack: its deps have the fake dependency "@modpack" (lip-package(7), "Dependency kinds"). */
        public boolean modpack() {
            return modpack;
        }
        /** The platforms of its client entries (none for a file built by hand: availability unknown). */
        private final Set<String> platforms;
        final boolean inherited;
        /**
         * Whether {@link #llRanges} and {@link #gameRanges} are inherited along its dependencies, as it declares none
         * of its own (lip-catalog(7), "Compatibility of the client"; {@link Catalog.Index#build}).
         */
        public boolean inherited() {
            return inherited;
        }

        /** deps: what lip derives for the entry of the platform (blank keys and ranges dropped). */
        PackageFile(String version, Map<String, String> deps, Collection<String> platforms) {
            this(version, deps, platforms, null);
        }

        /** catalogGames: the catalogue's {@code games.client} of the version, or null. */
        PackageFile(String version, Map<String, String> deps, Collection<String> platforms, List<String> catalogGames) {
            this(version, deps, platforms, catalogGames, false, false);
        }

        PackageFile(String version, Map<String, String> deps, Collection<String> platforms,
                    List<String> catalogGames, boolean platformSpecificGames, boolean lipManifest) {
            this.version = version == null ? "" : version;
            this.platformSpecificGames = platformSpecificGames;
            this.lipManifest = lipManifest;
            this.catalogGames = catalogGames == null ? null : Collections.unmodifiableList(new ArrayList<>(catalogGames));
            Map<String, String> all = new LinkedHashMap<>();
            List<String> ll = new ArrayList<>();
            List<String> game = new ArrayList<>();
            Map<String, String> other = new LinkedHashMap<>();
            boolean modpack = false;
            for (Map.Entry<String, String> e : deps.entrySet()) {
                // A bare name ("LeviLamina", "minecraft") is a repository of LiteLDev, as the engine reads it.
                String nk = Source.expandBare(CatalogStrings.trim(e.getKey()));
                String rng = CatalogStrings.trim(e.getValue());
                if (nk.isEmpty() || rng.isEmpty()) {
                    continue;
                }
                if (isFakeDependency(nk)) {
                    modpack |= MODPACK_KEY.equals(nk) && MODPACK_RANGE.equals(rng);
                    continue;
                }
                all.put(nk, rng);
                if (CatalogStrings.isLeviLamina(nk)) {
                    if (!ll.contains(rng)) {
                        ll.add(rng);
                    }
                    continue;
                }
                if (ClientGame.isDependency(nk)) {
                    // Never installed; a key with a variant names nothing the game satisfies (kept in dependencies).
                    if (ClientGame.isGameDependency(nk) && !game.contains(rng)) {
                        game.add(rng);
                    }
                    continue;
                }
                if (GameDependency.isBds(nk)) {
                    continue; // the server: virtual, and no dependency a client entry installs
                }
                other.put(nk, rng);
            }
            this.dependencies = Collections.unmodifiableMap(all);
            this.llRanges = Collections.unmodifiableList(ll);
            this.gameRanges = Collections.unmodifiableList(game);
            this.otherDependencies = Collections.unmodifiableMap(other);
            this.modpack = modpack;
            this.platforms = Collections.unmodifiableSet(new LinkedHashSet<>(platforms));
            this.inherited = false;
        }

        /** f with the loader and game ranges inherited along its dependencies. */
        private PackageFile(PackageFile f, List<String> llRanges, List<String> gameRanges) {
            this.version = f.version;
            this.dependencies = f.dependencies;
            this.llRanges = Collections.unmodifiableList(new ArrayList<>(llRanges));
            this.gameRanges = Collections.unmodifiableList(new ArrayList<>(gameRanges));
            this.catalogGames = f.catalogGames;
            this.platformSpecificGames = f.platformSpecificGames;
            this.lipManifest = f.lipManifest;
            this.otherDependencies = f.otherDependencies;
            this.modpack = f.modpack;
            this.platforms = f.platforms;
            this.inherited = true;
        }

        PackageFile inherit(List<String> llRanges, List<String> gameRanges) {
            return new PackageFile(this, llRanges, gameRanges);
        }

        /** Whether it declares nothing about where it runs but has dependencies to inherit that from. */
        boolean inherits() {
            return (catalogGames == null || catalogGames.isEmpty()) && llRanges.isEmpty() && gameRanges.isEmpty()
                    && !otherDependencies.isEmpty();
        }

        public static PackageFile of(String version, Map<String, String> dependencies, String... platforms) {
            return new PackageFile(version, dependencies == null ? Collections.emptyMap() : dependencies,
                    Arrays.asList(platforms));
        }

        /** A file with the catalogue's games of the client (null when unknown). */
        public static PackageFile of(String version, Map<String, String> dependencies, List<String> catalogGames,
                                     String... platforms) {
            return new PackageFile(version, dependencies == null ? Collections.emptyMap() : dependencies,
                    Arrays.asList(platforms), catalogGames);
        }

        public Set<String> platforms() {
            return platforms;
        }

        public CatalogModels.Availability availability(String rid) {
            return CatalogModels.Availability.of(platforms(), rid);
        }

        @Override
        public String toString() {
            return "PackageFile{" + version + ", ll=" + llRanges + (gameRanges.isEmpty() ? "" : ", game=" + gameRanges)
                    + (catalogGames == null ? "" : ", games=" + catalogGames) + ", deps=" + otherDependencies + ", platforms=" + platforms() + "}";
        }
    }

    public final static class Variant {
        final String key;
        public String key() {
            return key;
        }
        final String packageIdentifier;
        public String packageIdentifier() {
            return packageIdentifier;
        }
        final List<String> versions;
        public List<String> versions() {
            return versions;
        }
        final List<String> llRanges;
        public List<String> llRanges() {
            return llRanges;
        }
        final List<CatalogModels.PackageFile> files;
        public List<CatalogModels.PackageFile> files() {
            return files;
        }

        public Variant(String key, String packageIdentifier, List<CatalogModels.PackageFile> files) {
            this.key = key == null ? "" : key;
            this.packageIdentifier = packageIdentifier == null ? "" : packageIdentifier;
            List<CatalogModels.PackageFile> fs = files == null ? Collections.emptyList() : new ArrayList<>(files);
            List<String> vs = new ArrayList<>();
            List<String> ll = new ArrayList<>();
            for (CatalogModels.PackageFile f : fs) {
                vs.add(f.version);
                for (String r : f.llRanges) {
                    if (!ll.contains(r)) {
                        ll.add(r);
                    }
                }
            }
            this.files = Collections.unmodifiableList(fs);
            this.versions = Collections.unmodifiableList(vs);
            this.llRanges = Collections.unmodifiableList(ll);
        }

        public CatalogModels.PackageFile findFile(String version) {
            String want = CatalogModels.Versions.normalizeSemverInput(version);
            for (CatalogModels.PackageFile f : files) {
                if (CatalogModels.Versions.normalizeSemverInput(f.version).equalsIgnoreCase(want)) {
                    return f;
                }
            }
            return null;
        }

        public CatalogModels.Availability availability(String rid) {
            CatalogModels.Availability best = null;
            for (CatalogModels.PackageFile f : files) {
                best = CatalogModels.Availability.best(best, f.availability(rid));
                if (best == CatalogModels.Availability.AVAILABLE) {
                    break;
                }
            }
            return best == null ? CatalogModels.Availability.UNKNOWN : best;
        }

        /** The files, the newest first by SemVer precedence (lip-catalog(7), "Installing from the catalogue"). */
        public List<CatalogModels.PackageFile> sortedFiles() {
            List<CatalogModels.PackageFile> out = new ArrayList<>(files);
            out.sort((a, b) -> -CatalogModels.Versions.compare(a.version, b.version));
            return out;
        }

        @Override
        public String toString() {
            return "Variant{" + packageIdentifier + " " + versions + "}";
        }
    }

    /** Version helpers of the catalogue: game versions (dotted numbers) and the catalogue's loader ranges. */
    public final static class Versions {
        private Versions() {
        }

        private static final Pattern DIGITS = Pattern.compile("^[0-9]+$");
        private static final Pattern COMPARATOR = Pattern.compile("^(>=|<=|>|<|=)\\s*(.+)$", Pattern.DOTALL);

        static String normalizeSemverInput(String s) {
            return org.levimc.lip.versions.Versions.normalizeSemverInput(s);
        }

        /** s as a SemVer after an optional leading "v"; null when it is not one. */
        public static SemVer parseSemver(String s) {
            return SemVer.parse(normalizeSemverInput(s));
        }

        static SemVer parseLoose(String v) {
            String s = normalizeSemverInput(v);
            String core = s.split("[-+]", 2)[0];
            String rest = s.substring(core.length());
            int dots = core.length() - core.replace(".", "").length();
            for (int i = dots; i < 2 && !core.isEmpty(); i++) core += ".0";
            return SemVer.parse(core + rest);
        }

        static int compare(String a, String b) {
            return org.levimc.lip.versions.Versions.compare(a, b);
        }

        static int compareVersions(String a, String b) {
            return org.levimc.lip.versions.Versions.compareVersions(a, b);
        }

        public static int comparePlanVersions(String a, String b) {
            SemVer av = parseSemver(a), bv = parseSemver(b);
            return av != null && bv != null ? Integer.signum(av.compareTo(bv)) : compareVersions(a, b);
        }

        /** One space-separated token of a catalogue range: a comparator, a wildcard ("1.x", "1.2.*") or a version. */
        private static boolean tokenMatches(SemVer target, String token) {
            Matcher m = COMPARATOR.matcher(token);
            if (m.matches()) {
                SemVer v = parseSemver(m.group(2));
                if (v == null) {
                    return false;
                }
                int c = target.compareTo(v);
                switch (m.group(1)) {
                    case ">=":
                        return c >= 0;
                    case "<=":
                        return c <= 0;
                    case ">":
                        return c > 0;
                    case "<":
                        return c < 0;
                    default:
                        return c == 0;
                }
            }
            String[] parts = normalizeSemverInput(token).split("\\.", -1);
            int at = -1;
            for (int i = 0; i < parts.length && at < 0; i++) {
                if (parts[i].equals("*") || parts[i].equalsIgnoreCase("x")) at = i;
            }
            if (at >= 0 && parts.length <= 3) {
                // "*", "M.*", "M.m.*": the core's leading numbers equal, the rest wildcards.
                BigInteger[] core = {target.major, target.minor};
                for (int i = 0; i < parts.length; i++) {
                    boolean wild = parts[i].equals("*") || parts[i].equalsIgnoreCase("x");
                    if (i < at ? !DIGITS.matcher(parts[i]).matches() || !core[i].equals(new BigInteger(parts[i])) : !wild) {
                        return false;
                    }
                }
                return true;
            }
            SemVer v = parseSemver(token);
            return v != null && target.compareTo(v) == 0;
        }

        /**
         * Whether version matches every space-separated token of expr: the subset of ranges that earlier launchers
         * read ("1.x", "&gt;=1.0.0 &lt;2.0.0"). The catalogue's ranges are lip's ({@link #compatible}).
         */
        public static boolean inRange(String version, String expr) {
            SemVer target = parseSemver(version);
            String e = CatalogStrings.trim(expr);
            if (target == null || e.isEmpty()) {
                return false;
            }
            for (String t : e.split("\\s+")) {
                if (!tokenMatches(target, t)) {
                    return false;
                }
            }
            return true;
        }

        /**
         * Whether version (an optional leading "v" apart) is contained by one of ranges, each read with lip's range
         * grammar (lip-package(7), "Terms"); a range that is not one contains nothing.
         */
        public static boolean compatible(String version, List<String> ranges) {
            SemVer v = ranges == null ? null : parseSemver(version);
            if (v == null) {
                return false;
            }
            for (String r : ranges) {
                SemVer.Range range = SemVer.Range.parse(CatalogStrings.trim(r));
                if (range != null && range.matches(v)) {
                    return true;
                }
            }
            return false;
        }

        public static boolean compatibleWithAny(List<String> ranges, List<String> versions) {
            if (versions == null) {
                return false;
            }
            for (String v : versions) {
                if (compatible(v, ranges)) {
                    return true;
                }
            }
            return false;
        }

        /**
         * Whether the game version {@code game} ("1.21.132.1", or a game of the loader list "1.21.132.01") satisfies one of the
         * ranges of a game dependency ({@link PackageFile#gameRanges}); true when there are none (any game does).
         */
        public static boolean gameCompatible(String game, List<String> gameRanges) {
            if (gameRanges == null || gameRanges.isEmpty()) {
                return true;
            }
            String g = normalizeSemverInput(game);
            for (String r : gameRanges) {
                // lip's ranges: one that is not a range is satisfied by no game.
                if (ClientGame.satisfies(g, r)) {
                    return true;
                }
            }
            return false;
        }

        /**
         * Whether the game version {@code game} ("1.21.132.1", "1.21.132.01", "1.21.132" or "1.21.132-patch.1") is one
         * of the catalogue's games {@code games} ("major.minor.patch"): they are compared by major.minor.patch.
         */
        public static boolean inCatalogGames(String game, List<String> games) {
            if (games == null) return false;
            String core = gameCore(game);
            if (core.isEmpty()) return false;
            for (String g : games) {
                if (core.equals(gameCore(g))) return true;
            }
            return false;
        }

        /** "major.minor.patch" of a game version, leading zeros dropped; "" when it is none. */
        static String gameCore(String game) {
            String g = normalizeSemverInput(game);
            int patch = g.indexOf("-patch.");
            if (patch >= 0) g = g.substring(0, patch);
            List<String> v = ClientGame.versions(g);
            return v.isEmpty() ? "" : v.get(0);
        }

        /**
         * Whether a file's game condition allows the game version {@code game}: the catalogue's games when it gives
         * them (derived along the dependencies, so they take the place of the file's own game ranges), else its game
         * ranges ({@link #gameCompatible}). LeviLamina ranges are checked apart.
         */
        public static boolean runsOn(PackageFile f, String game) {
            if (f.catalogGames != null) return inCatalogGames(game, f.catalogGames);
            return gameCompatible(game, f.gameRanges);
        }

        /**
         * Whether the game version {@code game} satisfies every range of {@code gameRanges} (as setting up an instance
         * requires, lip-catalog(7), "Setting up an instance"); true when there are none.
         */
        public static boolean gameCompatibleAll(String game, List<String> gameRanges) {
            if (gameRanges == null) return true;
            for (String r : gameRanges) {
                if (!gameCompatible(game, Collections.singletonList(r))) return false;
            }
            return true;
        }

        /** Whether a file names a game condition: the catalogue's games, or its own game ranges. */
        public static boolean namesGame(PackageFile f) {
            return f.catalogGames != null || !f.gameRanges.isEmpty();
        }

        /** The games of the loader list db that a file supports: those LeviLamina ranges allow, that its game condition allows. */
        public static List<String> supportedGameVersionsOf(PackageFile f, LoaderDb db) {
            List<String> out = supportedGameVersions(f.llRanges, db);
            out.removeIf(g -> !runsOn(f, g));
            return out;
        }

        public static List<String> supportedGameVersions(List<String> ranges, LoaderDb db) {
            List<String> out = new ArrayList<>();
            if (ranges == null || ranges.isEmpty() || db == null) {
                return out;
            }
            for (String game : db.gameVersions()) {
                if (!game.trim().isEmpty() && compatibleWithAny(ranges, db.versions(game))) {
                    out.add(game.trim());
                }
            }
            return out;
        }

        public static String pickTargetVersion(List<String> versions) {
            String first = "";
            if (versions == null) {
                return first;
            }
            for (String v : versions) {
                v = CatalogStrings.trim(v);
                if (v.isEmpty()) {
                    continue;
                }
                if (first.isEmpty()) {
                    first = v;
                }
                if (isStable(v)) {
                    return v;
                }
            }
            return first;
        }

        /** Whether target names another version than modVersion (an update is possible). */
        public static boolean canUpdate(String modVersion, String target) {
            return !target.isEmpty() && !normalizeSemverInput(modVersion).equalsIgnoreCase(normalizeSemverInput(target));
        }

        static boolean isPrerelease(String v) {
            return org.levimc.lip.versions.Versions.isPrerelease(v);
        }

        static boolean isStable(String v) {
            return org.levimc.lip.versions.Versions.isStable(v);
        }
    }

    public enum Availability {
        AVAILABLE,
        UNKNOWN,
        UNAVAILABLE;

        public static CatalogModels.Availability best(CatalogModels.Availability a, CatalogModels.Availability b) {
            if (a == null) {
                return b;
            }
            if (b == null) {
                return a;
            }
            return a.ordinal() <= b.ordinal() ? a : b;
        }

        public static CatalogModels.Availability of(Collection<String> platforms, String rid) {
            if (platforms == null || platforms.isEmpty()) {
                return UNKNOWN;
            }
            for (String p : platforms) {
                if (Catalog.Index.selects(p, rid)) {
                    return AVAILABLE;
                }
            }
            return UNAVAILABLE;
        }
    }

    public final static class InstallState {
        public static final InstallState NOT_INSTALLED = new InstallState(false, false, "", "");

        final boolean installed;
        public boolean installed() {
            return installed;
        }
        final boolean explicit;
        public boolean explicit() {
            return explicit;
        }
        final String installedVersion;
        public String installedVersion() {
            return installedVersion;
        }
        final String error;
        public String error() {
            return error;
        }

        public InstallState(boolean installed, boolean explicit, String installedVersion, String error) {
            this.installed = installed;
            this.explicit = explicit;
            this.installedVersion = installedVersion == null ? "" : installedVersion;
            this.error = error == null ? "" : error;
        }

        public static InstallState installed(boolean explicit, String version) {
            return new InstallState(true, explicit, version, "");
        }

        public static InstallState failed(String code) {
            return new InstallState(false, false, "", code);
        }

        @Override
        public String toString() {
            return "InstallState{installed=" + installed + ", explicit=" + explicit + ", version=" + installedVersion
                    + (error.isEmpty() ? "" : ", error=" + error) + "}";
        }
    }
}
