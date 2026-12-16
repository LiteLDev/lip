// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import java.util.List;
import java.util.Map;

import org.levimc.lip.engine.Cancel;
import org.levimc.lip.versions.GameVersion;

/**
 * The catalogue of levimc.org (prot/lip-catalog.7.scd) as a launcher reads it: its mods that have a client entry for the
 * platform of the instances ({@link CatalogEnv#platform()}), kept in memory and in a copy on disk, with the search and
 * filters of its window ({@link Search}). A program builds one over its {@link CatalogEnv}, or sets the default one
 * with {@link #init} and reads it with {@link #get}.
 */
public final class Catalog {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    public static final class Result {
        private Result() { throw new UnsupportedOperationException(); }

        public Index index() { throw new UnsupportedOperationException(); }

        public long fetchedAtMs() { throw new UnsupportedOperationException(); }

        public boolean stale() { throw new UnsupportedOperationException(); }

        public CatalogException error() { throw new UnsupportedOperationException(); }
    }

    public static final class Index {
        private Index() { throw new UnsupportedOperationException(); }

        public static final class Reference {
            private Reference() { throw new UnsupportedOperationException(); }

            public String id() { throw new UnsupportedOperationException(); }

            public String variant() { throw new UnsupportedOperationException(); }

            public String version() { throw new UnsupportedOperationException(); }
        }

        public List<CatalogModels.Package> packages() { throw new UnsupportedOperationException(); }

        public int size() { throw new UnsupportedOperationException(); }

        /**
         * The lower-case "host/owner/repo" an identifier names ("owner/repo" is on github.com, a bare name such as
         * "levilamina" is github.com/liteldev/levilamina, as in the deps of a lip.toml); no variant or version.
         */
        public static String lookupKey(String v) { throw new UnsupportedOperationException(); }

        /** "[https://][host/]owner/repo[#variant][@version]"; null when s names no package. */
        public static Index.Reference parseReference(String s) { throw new UnsupportedOperationException(); }

        public static String detailUrl(String base, String identifier) { throw new UnsupportedOperationException(); }

        public CatalogModels.Package find(String identifier) { throw new UnsupportedOperationException(); }
    }

    public static final class Search {
        static {
            if (true) throw new UnsupportedOperationException();
        }

        private Search() { throw new UnsupportedOperationException(); }

        /** Tag keys a filter includes, and those it excludes. */
        public static final class Facet {
            static {
                if (true) throw new UnsupportedOperationException();
            }

            public static final Search.Facet EMPTY;

            public List<String> inc() { throw new UnsupportedOperationException(); }

            public List<String> exc() { throw new UnsupportedOperationException(); }

            public Facet(List<String> inc, List<String> exc) { throw new UnsupportedOperationException(); }
        }

        /** The search, the filters (the site's catalog-query.ts, plus the LeviLamina version) and the sort. */
        public static final class Query {
            public Query() { throw new UnsupportedOperationException(); }

            public String text() { throw new UnsupportedOperationException(); }
            /** Sets {@link #text()}; this query. */
            public Query text(String text) { throw new UnsupportedOperationException(); }

            /** Categories ({@link #CATEGORIES}), any of them; none is all. */
            public List<String> categories() { throw new UnsupportedOperationException(); }
            /** Sets {@link #categories()}; this query. */
            public Query categories(List<String> categories) { throw new UnsupportedOperationException(); }

            /** Catalogue game versions, any of them. */
            public List<String> gv() { throw new UnsupportedOperationException(); }
            /** Sets {@link #gv()}; this query. */
            public Query gv(List<String> gv) { throw new UnsupportedOperationException(); }

            /** Tag keys ({@link CatalogFacets#tagKey}): every included one, none of the excluded. */
            public Search.Facet tags() { throw new UnsupportedOperationException(); }
            /** Sets {@link #tags()}; this query. */
            public Query tags(Search.Facet tags) { throw new UnsupportedOperationException(); }

            /** License families or SPDX ids, any of them. */
            public List<String> licenses() { throw new UnsupportedOperationException(); }
            /** Sets {@link #licenses()}; this query. */
            public Query licenses(List<String> licenses) { throw new UnsupportedOperationException(); }

            /** Bare ids every result depends on (any case). */
            public List<String> deps() { throw new UnsupportedOperationException(); }
            /** Sets {@link #deps()}; this query. */
            public Query deps(List<String> deps) { throw new UnsupportedOperationException(); }

            /** Owners, any of them (any case). */
            public List<String> authors() { throw new UnsupportedOperationException(); }
            /** Sets {@link #authors()}; this query. */
            public Query authors(List<String> authors) { throw new UnsupportedOperationException(); }

            public String sort() { throw new UnsupportedOperationException(); }
            /** Sets {@link #sort()}; this query. */
            public Query sort(String sort) { throw new UnsupportedOperationException(); }

            /** A LeviLamina version results support ("" = any); off without {@link #db}. */
            public String loaderVersion() { throw new UnsupportedOperationException(); }
            /** Sets {@link #loaderVersion()}; this query. */
            public Query loaderVersion(String loaderVersion) { throw new UnsupportedOperationException(); }

            public LoaderDb db() { throw new UnsupportedOperationException(); }
            /** Sets {@link #db()}; this query. */
            public Query db(LoaderDb db) { throw new UnsupportedOperationException(); }

            public Search.Query copy() { throw new UnsupportedOperationException(); }
        }

        /** What a query gives: the matches in order, what each filter offers, and how many results each option would give. */
        public static final class Result {
            private Result() { throw new UnsupportedOperationException(); }

            public List<CatalogModels.Package> matched() { throw new UnsupportedOperationException(); }

            public Search.Options options() { throw new UnsupportedOperationException(); }

            /**
             * By option: an option of an OR group (category, game version, license, author) counted as the group's only
             * value, one of an AND group (tags, dependencies) as added to it (an excluded tag as included instead);
             * the other groups as they are. The options and the query's own values are counted.
             */
            public Map<String, Integer> categoryCounts() { throw new UnsupportedOperationException(); }

            /**
             * By option: an option of an OR group (category, game version, license, author) counted as the group's only
             * value, one of an AND group (tags, dependencies) as added to it (an excluded tag as included instead);
             * the other groups as they are. The options and the query's own values are counted.
             */
            public Map<String, Integer> gvCounts() { throw new UnsupportedOperationException(); }

            /**
             * By option: an option of an OR group (category, game version, license, author) counted as the group's only
             * value, one of an AND group (tags, dependencies) as added to it (an excluded tag as included instead);
             * the other groups as they are. The options and the query's own values are counted.
             */
            public Map<String, Integer> tagCounts() { throw new UnsupportedOperationException(); }

            /**
             * By option: an option of an OR group (category, game version, license, author) counted as the group's only
             * value, one of an AND group (tags, dependencies) as added to it (an excluded tag as included instead);
             * the other groups as they are. The options and the query's own values are counted.
             */
            public Map<String, Integer> licenseCounts() { throw new UnsupportedOperationException(); }

            /**
             * By option: an option of an OR group (category, game version, license, author) counted as the group's only
             * value, one of an AND group (tags, dependencies) as added to it (an excluded tag as included instead);
             * the other groups as they are. The options and the query's own values are counted.
             */
            public Map<String, Integer> depCounts() { throw new UnsupportedOperationException(); }

            /**
             * By option: an option of an OR group (category, game version, license, author) counted as the group's only
             * value, one of an AND group (tags, dependencies) as added to it (an excluded tag as included instead);
             * the other groups as they are. The options and the query's own values are counted.
             */
            public Map<String, Integer> authorCounts() { throw new UnsupportedOperationException(); }
        }

        /** A license family and its SPDX ids (by frequency; none for "none"). */
        public static final class LicenseOption {
            private LicenseOption() { throw new UnsupportedOperationException(); }

            public String family() { throw new UnsupportedOperationException(); }

            public List<String> ids() { throw new UnsupportedOperationException(); }
        }

        /** What each filter offers for pkgs. */
        public static final class Options {
            private Options() { throw new UnsupportedOperationException(); }

            /** The categories, always all of them ({@link #CATEGORIES}). */
            public List<String> categories() { throw new UnsupportedOperationException(); }

            /** The catalogue's game versions, newest first. */
            public List<String> gv() { throw new UnsupportedOperationException(); }

            /** Featured tags some package has (in their order), then the other tag keys by frequency. */
            public List<String> tags() { throw new UnsupportedOperationException(); }

            /** The families some package is under, in their order. */
            public List<Search.LicenseOption> licenses() { throw new UnsupportedOperationException(); }

            /** Bare dependency ids by frequency. */
            public List<String> deps() { throw new UnsupportedOperationException(); }

            /** Owners by frequency. */
            public List<String> authors() { throw new UnsupportedOperationException(); }
        }

        /** The search score with a search, else the index's order. */
        public static final String SORT_RELEVANCE = "relevance";

        /** By {@code Popularity}'s percentile. */
        public static final String SORT_POPULARITY = "popularity";

        public static final String SORT_UPDATED = "updated";

        /** By the catalogue's "created" (the first release). */
        public static final String SORT_NEWEST = "newest";

        /** The sorts, in the order the screen lists them. */
        public static final List<String> SORTS;

        /** Categories (query key "category"): a mod, or a modpack (its latest version is one). */
        public static final String CATEGORY_MOD = "mod";

        public static final String CATEGORY_MODPACK = "modpack";

        /** The categories, in the order the screen lists them. */
        public static final List<String> CATEGORIES;

        /** How many filters are on (the search, sort and LeviLamina version do not count). */
        public static int filterCount(Search.Query q) { throw new UnsupportedOperationException(); }

        /** q without the facet filters: the search, sort and LeviLamina version stay. */
        public static Search.Query clearFilters(Search.Query q) { throw new UnsupportedOperationException(); }

        /** A tag through a chip's states: off, included, excluded, off. A hidden tag is ignored; an alias is its featured tag. */
        public static Search.Facet cycleTag(Search.Facet f, String tag) { throw new UnsupportedOperationException(); }

        /** values with value added, or removed when present (ignoring case). */
        public static List<String> toggle(List<String> values, String value) { throw new UnsupportedOperationException(); }

        /** p's category: {@link #CATEGORY_MODPACK} for a modpack, else {@link #CATEGORY_MOD}. */
        public static String category(CatalogModels.Package p) { throw new UnsupportedOperationException(); }

        public static boolean hidden(CatalogModels.Package p) { throw new UnsupportedOperationException(); }

        public static String normalizeLoaderFilter(String v) { throw new UnsupportedOperationException(); }

        /** The visible packages matching q, sorted, with the filter options and counts. */
        public static Search.Result run(List<CatalogModels.Package> pkgs, Search.Query q) { throw new UnsupportedOperationException(); }

        public static long updatedTime(String s) { throw new UnsupportedOperationException(); }

        public static Search.Options options(List<CatalogModels.Package> pkgs) { throw new UnsupportedOperationException(); }
    }

    /**
     * How long a fetched catalogue is used without the network (lip's and LeviLauncher's: ten minutes, the API's
     * max-age). After that every document is revalidated (Cache-Control: max-age=0 through the HTTP cache, so an
     * unchanged one is a 304 to If-None-Match / If-Modified-Since), and the copy on disk serves when that fails.
     */
    public static final long MAX_AGE_MS;

    /**
     * The name of the copy on disk in {@link CatalogEnv#dataDir()}: of files of version 5 of the API, so that a copy
     * that an earlier SDK wrote of another version is never read.
     */
    public static final String CACHE_FILE = "catalog.v5.json";

    /** A catalogue over env, with its copy on disk in its data directory, and the files from levimc.org. */
    public Catalog(CatalogEnv env) { throw new UnsupportedOperationException(); }

    /**
     * A catalogue over env whose files are below baseUrl (tests), with the versions of the client from levimc.org
     * ({@link ClientVersions#DEFAULT_BASE_URL}).
     */
    public Catalog(CatalogEnv env, String baseUrl) { throw new UnsupportedOperationException(); }

    /**
     * A catalogue over env whose files are below baseUrl, and whose files of the versions of the client are below
     * mcBaseUrl (tests); null or blank means levimc.org's.
     */
    public Catalog(CatalogEnv env, String baseUrl, String mcBaseUrl) { throw new UnsupportedOperationException(); }

    /** Makes a catalogue over env the default one ({@link #get}), replacing any; returns it. */
    public static Catalog init(CatalogEnv env) { throw new UnsupportedOperationException(); }

    /** Sets the default catalogue (null: none). */
    public static void setDefault(Catalog catalog) { throw new UnsupportedOperationException(); }

    /** The default catalogue; IllegalStateException before {@link #init}. */
    public static Catalog get() { throw new UnsupportedOperationException(); }

    public CatalogEnv env() { throw new UnsupportedOperationException(); }

    /** The loader list, read from the file of LeviLamina of this catalogue with the same environment. */
    public LoaderDbClient loaderDb() { throw new UnsupportedOperationException(); }

    /** The versions of the client of levimc.org, read with the same environment. */
    public ClientVersions clientVersions() { throw new UnsupportedOperationException(); }

    public Result cached() { throw new UnsupportedOperationException(); }

    /** When the catalogue was last fetched; 0 when never (the copy is written right after each fetch). */
    public long lastFetchedAtMs() { throw new UnsupportedOperationException(); }

    /** The catalogue without the network: the one in memory, else the disk copy whatever its age; null when none. */
    public Index offlineIndex() { throw new UnsupportedOperationException(); }

    public Result load(boolean refresh, Cancel c) throws CatalogException { throw new UnsupportedOperationException(); }

    public CatalogModels.Detail fetchDetail(String identifier, boolean refresh, Cancel ctx) throws CatalogException { throw new UnsupportedOperationException(); }

    public CatalogModels.Package findPackage(String identifier, Cancel ctx) throws CatalogException { throw new UnsupportedOperationException(); }

    /** The READMEs of a package as its file of the catalogue has them (those without text left out). */
    public List<CatalogModels.ReadmeEntry> readmes(String identifier, Cancel ctx) throws CatalogException { throw new UnsupportedOperationException(); }

    /**
     * The README of a package to show in an interface whose language is language ("en", "zh-Hans" or "zh-Hant"):
     * {@link CatalogModels.ReadmeEntry#pick} of {@link #readmes}; null when it has none.
     */
    public CatalogModels.ReadmeEntry readme(String identifier, String language, Cancel ctx) throws CatalogException { throw new UnsupportedOperationException(); }

    /** The side of the server, and that of the client, of {@link #gameVersions}. */
    public static final String SIDE_SERVER = "server";

    /** The side of the server, and that of the client, of {@link #gameVersions}. */
    public static final String SIDE_CLIENT = "client";

    /**
     * The builds of the game of side for platform, each with its game versions ({@code Versions#parseGame}), in the
     * order of its list (prot/lip-sdk.3.scd, "Game versions"): for {@link #SIDE_SERVER}, the strings of the array
     * {@code server/<platform>} of the builds list {@code https://levimc.org/api/v5/mc/bds/versions/index.json}
     * ({@code win-x64}, {@code linux-x64}), with the build hint "windows" or "linux"; for {@link #SIDE_CLIENT}, the
     * versions of the client of platform ({@link ClientVersions}), each game once, its previews named so. What is not a build is left out. None, without a request, for
     * another side or a platform without a list. The file is read through the HTTP cache as the files of the
     * catalogue are.
     *
     * @throws CatalogException {@code ERR_PKG_INDEX_UNAVAILABLE} when neither the site nor the cache has the list;
     *                          {@code ERR_PKG_TASK_CANCELLED} when cancel fires
     */
    public List<GameVersion> gameVersions(String side, String platform, Cancel cancel) throws CatalogException { throw new UnsupportedOperationException(); }

    /** Where the versions of a package come from when it is resolved ({@link #versionSource}). */
    public enum VersionSource {
        /** The git version tags of its repository: every package other than the game, LiteLDev's included. */
        GIT,
        /** The versions of the game ({@link #gameVersions}): github.com/LiteLDev/minecraft and github.com/LiteLDev/bds. */
        GAME
    }

    /** Where the versions of the package id (without a variant) come from when it is resolved. */
    public static VersionSource versionSource(String id) { throw new UnsupportedOperationException(); }

    /**
     * The versions that the catalogue lists for a package: the "version" of each member of "versions" of its file of
     * the catalogue, {@code https://levimc.org/api/v5/mods/<id>/index.json}, in its order. A read for user interfaces
     * only: what an engine resolves a package to comes from its source ({@link #versionSource}), never from this list.
     *
     * @throws CatalogException {@code ERR_PKG_NOT_FOUND} when the catalogue has no file for it;
     *                          {@code ERR_PKG_INDEX_UNAVAILABLE} when the file cannot be read;
     *                          {@code ERR_PKG_TASK_CANCELLED} when ctx fires
     */
    public List<String> versionList(String id, Cancel ctx) throws CatalogException { throw new UnsupportedOperationException(); }
}
