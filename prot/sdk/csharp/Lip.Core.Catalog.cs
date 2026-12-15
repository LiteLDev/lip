// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Core): namespace
// Lip.Core.Catalog.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Core that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using Flurl.Http;
using Lip.Core.Infrastructure;
using Lip.Core.Mcmod;
using Semver;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;

namespace Lip.Core.Catalog;

/// <summary>
/// One entry of a variant of a version of a mod: what the variant is built for, and the
/// packages that it depends on, by their ids, with the range of each. Variant is "" for the
/// default variant.
/// </summary>
public sealed record CatalogBuild(
    string Variant,
    string Side,
    string Platform,
    IReadOnlyDictionary<string, string> Dependencies);

/// <summary>
/// Whether the versions of a mod of the catalogue fit a workspace. This is what the catalogue
/// tells before anything is installed; lip install decides.
/// </summary>
public static class CatalogCompatibility {
  /// <summary>
  /// The platform of every environment (prot/lip.1.scd, "Environment"): an entry for another
  /// platform is never installed. An entry that names no platform is taken to be for it.
  /// </summary>
  public const string Platform = "win-x64";

  /// <summary>
  /// Whether a variant of a version of a mod fits the game and the LeviLamina of a workspace.
  /// The version must have an entry of the variant for a server, and in one such entry, of
  /// the platform of lip, every range of a dependency on LeviLamina or on the game must
  /// contain the installed version of it. When the catalogue says which games the version runs
  /// on as a server ("games"), derived along all of its dependencies, the game must be one of
  /// them instead of being in the ranges of its own dependencies on the game. So a variant that depends on neither fits any
  /// workspace, and one that depends on LeviLamina fits no workspace without LeviLamina. A
  /// version whose variants the file does not list fits, and a range that lip cannot read
  /// rules nothing out.
  /// </summary>
  public static bool IsCompatible(
      CatalogVersion version,
      string variant,
      CatalogWorkspace workspace) => throw null!;

  /// <summary>
  /// Whether an entry for a server of a variant of a version of the mod depends on
  /// LeviLamina: what to tell the user when no version fits.
  /// </summary>
  public static bool NeedsLoader(CatalogDetail detail, string variant) => throw null!;

  /// <summary>
  /// The versions of a mod that fit a workspace in a variant, in the order of the file, which
  /// lists the newest first.
  /// </summary>
  public static IReadOnlyList<CatalogVersion> Versions(
      CatalogDetail detail,
      string variant,
      CatalogWorkspace workspace) => throw null!;
}

/// <summary>
/// What the file of a mod adds to its entry in index.json.
/// </summary>
public sealed record CatalogDetail(
    string Id,
    string? License,
    string? Repository,
    string? LatestVersion,
    string? LatestVariant,
    IReadOnlyList<CatalogVersion> Versions,
    IReadOnlyList<CatalogReadme> Readmes) {
  /// <summary>
  /// The README to show in an interface whose language is language ("en", "zh-Hans" or
  /// "zh-Hant"), as levimc.org picks it: the one in that language; for Chinese, else the one in
  /// the other script, else any other Chinese one; else the first. Null when there is none.
  /// </summary>
  public string? Readme(string language) => throw null!;

  /// <summary>
  /// Every variant that a version of the mod has an entry for a server in, the default variant
  /// ("") first, the others as the file first names them; the default variant alone when the
  /// file lists no version.
  /// </summary>
  public IReadOnlyList<string> ServerVariants() => throw null!;
}

/// <summary>
/// Which mods of the catalogue to select: those that have an entry for Side (when not null),
/// carry every tag of IncludeTags and none of ExcludeTags (tags as CatalogQuery.DisplayTags gives
/// them), and run on one of GameVersions (when there are any).
/// </summary>
public sealed record CatalogFilter(
    string? Side,
    IReadOnlyCollection<string> IncludeTags,
    IReadOnlyCollection<string> ExcludeTags,
    IReadOnlyCollection<string> GameVersions) {
  /// <summary>
  /// The license families (CatalogQuery.LicenseFamily) a mod must be under one of, when any.
  /// </summary>
  public IReadOnlyCollection<string> Licenses { get; init; }

  /// <summary>
  /// The ids (CatalogQuery.DependencyKey) of the packages that the latest version of a mod must
  /// depend on, every one of them.
  /// </summary>
  public IReadOnlyCollection<string> IncludeDependencies { get; init; }

  /// <summary>
  /// The ids of the packages that the latest version of a mod must not depend on.
  /// </summary>
  public IReadOnlyCollection<string> ExcludeDependencies { get; init; }

  /// <summary>
  /// The categories (CatalogQuery.CategoriesOf) a mod must have one of, when any.
  /// </summary>
  public IReadOnlyCollection<string> Categories { get; init; }

  public static CatalogFilter For(string? side) => throw null!;
}

/// <summary>
/// The catalogue as index.json lists it, in its order.
/// </summary>
public sealed record CatalogIndex(IReadOnlyList<CatalogMod> Mods) {
  /// <summary>
  /// The mod of the catalogue that an installed package is of: the one whose id is the
  /// identity of the package without its variant (what follows #), whatever the case of the
  /// ASCII letters; null when the catalogue has no such mod.
  /// </summary>
  public CatalogMod? Find(string identity) => throw null!;
}

/// <summary>
/// A mod of the catalogue (prot/lip-tui.1.scd, "Catalogue"), as index.json lists it. Id is a
/// package argument that names the mod. GameVersions are the versions of the game that the mod
/// is shown with and filtered by: the member server of its "games" for a mod of the catalogue,
/// the versions of the game of its files for a project of CurseForge. Stars are a non-negative
/// integer, 0 when index.json does not give one (prot/lip-catalog.7.scd, "Members").
/// </summary>
public sealed record CatalogMod(
    string Id,
    string Name,
    string Description,
    string Owner,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Sides,
    IReadOnlyList<string> Platforms,
    IReadOnlyList<string> GameVersions,
    IReadOnlyDictionary<string, string> Dependencies,
    long Stars,
    DateTimeOffset? Updated,
    DateTimeOffset? Created,
    int RequiredBy,
    string Url,
    string? License = null) {
  /// <summary>
  /// How many times the mod was downloaded, a non-negative integer; null when index.json does
  /// not give one, which is not the same as never (prot/lip-catalog.7.scd, "Members").
  /// </summary>
  public long? Downloads { get; init; }

  /// <summary>
  /// Where the mod is listed.
  /// </summary>
  public CatalogSource Source { get; init; }

  /// <summary>
  /// Where the mod ranks among every mod of the catalogue by how popular it is, from 0 (none
  /// is more popular) to below 1 (CatalogPopularity); 0 for a project of CurseForge.
  /// </summary>
  public double Percentile { get; init; }

  /// <summary>
  /// How popular the mod is, as Resources shows it (CatalogPopularity); 0 for a project
  /// of CurseForge.
  /// </summary>
  public long Heat { get; init; }

  /// <summary>
  /// Whether the latest version of the mod is a modpack: whether its Kinds have "modpack"
  /// (prot/lip-catalog.7.scd, "Members"); false for a project of CurseForge.
  /// </summary>
  public bool Modpack => throw null!;

  /// <summary>
  /// What the latest version of the mod installs, as index.json says with "kinds": "modpack"
  /// alone, else any of "mod", "addon" (behavior or resource packs) and "world", in the order
  /// of CatalogQuery.Categories; without them, "mod". Empty for a project of CurseForge.
  /// </summary>
  public IReadOnlyList<string> Kinds { get; init; }

  /// <summary>
  /// Whether lip install of the latest version of the mod sets up a workspace without a game
  /// (prot/lip-install.1.scd, "Setting up"): it is a modpack, or depends on the server source
  /// or the loader source, as index.json says.
  /// </summary>
  public bool DeclaresGame => throw null!;

  /// <summary>
  /// The versions of the game, a.b.c, that the latest version of the mod runs on as a server,
  /// as the catalogue derives them along its dependencies; null when index.json does not say.
  /// </summary>
  public IReadOnlyList<string>? ServerGames { get; init; }

  /// <summary>
  /// Whether the latest version of the mod has an entry for the side.
  /// </summary>
  public bool RunsOn(string side) => throw null!;
}

/// <summary>
/// How popular the mods of the catalogue are, as every client of the catalogue tells it.
///
/// Among the N mods of index.json, a mod has k mods above it: the more of how many mods have
/// more stars and how many have more downloads (a mod whose downloads index.json does not
/// count has none). Its percentile is k / N, from 0 for a mod that none is above. Its heat is
/// the geometric mean of the stars and of the downloads that are k-th among those of every
/// mod, each sorted from the most: round(sqrt((S[k] + 1) * (D[k] + 1))) - 1, rounded half
/// away from zero. So heat never goes up with k, and is never above that of the mod itself.
/// </summary>
public static class CatalogPopularity {
  /// <summary>
  /// The mods of the catalogue, in their order, each with its percentile and its heat among
  /// them.
  /// </summary>
  public static IReadOnlyList<CatalogMod> Ranked(IReadOnlyList<CatalogMod> mods) => throw null!;
}

/// <summary>
/// Searching, filtering and ordering the mods of the catalogue, as levimc.org/mods does.
/// </summary>
public static class CatalogQuery {
  /// <summary>
  /// The featured tags of levimc.org/mods, in its order, with the tags that count as each:
  /// Modrinth's mod categories, with its ids and in its order
  /// (https://api.modrinth.com/v2/tag/category, project_type "mod"). The aliases are tags mods
  /// already use, the former featured tags (visual, teleport, anticheat, bugfix, protocol) among
  /// them, so that older manifests still group.
  /// </summary>
  public static IReadOnlyList<FeaturedTag> FeaturedTags { get; }

  /// <summary>
  /// The tags of a mod as they are shown and filtered: lower case, without the hidden ones, a
  /// tag of a featured group replaced by the id of the group, each once.
  /// </summary>
  public static IReadOnlyList<string> DisplayTags(CatalogMod mod) => throw null!;

  /// <summary>
  /// The label of a tag as DisplayTags gives it.
  /// </summary>
  public static string Label(string tag) => throw null!;

  /// <summary>
  /// The categories of levimc.org/mods, in its order, with their labels: mod, modpack, addon
  /// (behavior or resource packs) and world (CatalogMod.Kinds).
  /// </summary>
  public static IReadOnlyList<(string Id, string Label)> Categories { get; }

  /// <summary>
  /// The ids of the categories of a mod (Categories): its kinds, else a mod.
  /// </summary>
  public static IReadOnlyList<string> CategoriesOf(CatalogMod mod) => throw null!;

  /// <summary>
  /// The license families of levimc.org/mods, in its order, with their labels.
  /// </summary>
  public static IReadOnlyList<(string Id, string Label)> LicenseFamilies { get; }

  /// <summary>
  /// The SPDX id of the license of a mod as levimc.org/mods shows it, or null without one.
  /// </summary>
  public static string? LicenseOf(CatalogMod mod) => throw null!;

  /// <summary>
  /// The id of the license family of a mod (LicenseFamilies).
  /// </summary>
  public static string LicenseFamily(CatalogMod mod) => throw null!;

  /// <summary>
  /// What dependencies are compared by: the id of the package, in lower case, without a variant.
  /// </summary>
  public static string DependencyKey(string id) => throw null!;

  /// <summary>
  /// Whether a tag, as DisplayTags gives it, is a featured tag.
  /// </summary>
  public static bool IsFeatured(string tag) => throw null!;

  /// <summary>
  /// The label of a category, by its id; the id for what is none.
  /// </summary>
  public static string CategoryLabel(string category) => throw null!;

  /// <summary>
  /// The label of a license family, by its id; the id for what is none.
  /// </summary>
  public static string LicenseFamilyLabel(string family) => throw null!;

  /// <summary>
  /// The mods of the catalogue that the filter selects and that match the search, ordered by
  /// sort (CatalogSort). What the orders leave equal is in the order of index.json, then
  /// ordered by the id in lower case.
  /// </summary>
  public static IReadOnlyList<CatalogMod> Select(
      CatalogIndex index,
      string search,
      CatalogFilter filter,
      CatalogSort sort) => throw null!;

  /// <summary>
  /// The projects of CurseForge that were read for a search, in the order of CurseForge, that
  /// the filter selects. CurseForge matched them to the search.
  /// </summary>
  public static IReadOnlyList<CatalogMod> Select(
      CurseForgeListing listing,
      CatalogFilter filter) => throw null!;
}

/// <summary>
/// A README of a mod: its text and its language (a BCP 47 tag such as "en", "zh-Hans" or
/// "zh-Hant"), or null when the language is not known.
/// </summary>
public sealed record CatalogReadme(string? Lang, string Text);

/// <summary>
/// The response to a GET of a file of the catalogue: its status, its body for a 2xx status, and
/// its headers ETag and Last-Modified when it has them.
/// </summary>
public sealed record CatalogResponse(
    int Status,
    string? Body = null,
    string? ETag = null,
    string? LastModified = null);

/// <summary>
/// How the mods of Resources are ordered: the orders of levimc.org/mods, in its order.
/// </summary>
public enum CatalogSort {
  /// <summary>
  /// The order of index.json; with a search, the best match first, then that order.
  /// </summary>
  Relevance,
  /// <summary>
  /// The most popular first (CatalogPopularity), then the last updated.
  /// </summary>
  Popularity,
  /// <summary>
  /// The last updated first, then the most popular.
  /// </summary>
  Updated,
  /// <summary>
  /// The last created first, then the most popular.
  /// </summary>
  Newest
}

/// <summary>
/// Where the mods of Resources are listed.
/// </summary>
public enum CatalogSource {
  /// <summary>
  /// The catalogue (prot/lip-tui.1.scd, "Catalogue").
  /// </summary>
  LeviMC,
  /// <summary>
  /// CurseForge (prot/lip-tui.1.scd, "CurseForge").
  /// </summary>
  CurseForge
}

/// <summary>
/// Thrown when a file of the catalogue cannot be read.
/// </summary>
public class CatalogUnavailableException : Exception {
  // No public constructor.
  internal CatalogUnavailableException() => throw null!;
}

/// <summary>
/// One version of a mod, as its file of the catalogue lists it, with the entries of all of its
/// variants; there is none when the file does not say which variants the version has. Format is
/// 4 for a version read from a lip.toml, null for one read from a tooth.json.
/// </summary>
public sealed record CatalogVersion(
    string Version,
    bool Prerelease,
    DateTimeOffset? Released,
    IReadOnlyList<CatalogBuild> Builds,
    int? Format = null) {
  /// <summary>
  /// Whether the file says which variants the version has: it has variants, even with no
  /// entry ("variants": {}, or variants whose entries are []). A version with an entry lists
  /// them.
  /// </summary>
  public bool ListsVariants { get => throw null!; init => throw null!; }

  /// <summary>
  /// The versions of the game, a.b.c, that the version runs on as a server, as the catalogue
  /// derives them along its dependencies on the server source ("games": { "server": [...] });
  /// null when the file does not say, and CatalogCompatibility then reads the dependencies.
  /// </summary>
  public IReadOnlyList<string>? ServerGames { get; init; }

  /// <summary>
  /// The variants that the version offers to lip (prot/lip-catalog.7.scd, "Offered variants"):
  /// those that have an entry for a server, the default variant ("") first, but for a variant
  /// "client" or "client_" followed by y of a version read from a tooth.json, which is for the
  /// client only (prot/lip-compatibility.7.scd, "tooth.json"); the default variant alone when
  /// the version has no variants. A version whose variants have no entry for a server offers
  /// none.
  /// </summary>
  public IReadOnlyList<string> Variants => throw null!;

  /// <summary>
  /// The entries of a variant for a server.
  /// </summary>
  public IEnumerable<CatalogBuild> ServerBuilds(string variant) => throw null!;

  /// <summary>
  /// The latest of versions, listed newest first: the newest that is not a prerelease, or the
  /// newest when every one is; null for none.
  /// </summary>
  public static CatalogVersion? Latest(IReadOnlyList<CatalogVersion> versions) => throw null!;
}

/// <summary>
/// The versions of the game and of LeviLamina that a workspace has; null for what it lacks.
/// </summary>
public sealed record CatalogWorkspace(string? Game, string? Loader) {
  /// <summary>
  /// What the installed packages of a workspace (LipClient.ListPackages) say.
  /// </summary>
  public static CatalogWorkspace Of(IEnumerable<InstalledPackage> packages) => throw null!;
}

/// <summary>
/// Reads CurseForge for Resources (prot/lip-tui.1.scd, "CurseForge") with an API key, and
/// keeps nothing on disk. A feed of a search in an order is kept for ten minutes
/// (ModCatalogClient.StaleAfter), and so are the classes of Minecraft Bedrock and the files of
/// the projects.
///
/// get reads the text at a URL of the API: an HTTPS GET with the API key when not given, and
/// none without a key (Available). apiKey is the API key, CurseForge.ApiKey when not given. clock
/// tells the time in milliseconds. A client that is not enabled reads nothing.
/// </summary>
public sealed partial class CurseForgeCatalogClient(
    Func<string, CancellationToken, Task<string>>? get = null,
    Func<long>? clock = null,
    bool enabled = true,
    string? apiKey = null) {
  /// <summary>
  /// The slugs of the classes of Minecraft Bedrock whose content a server uses.
  /// </summary>
  public static IReadOnlyList<string> ClassSlugs { get; }

  /// <summary>
  /// Whether CurseForge can be read: not without an API key.
  /// </summary>
  public bool Available => throw null!;

  /// <summary>
  /// Whether an id is that of a project of CurseForge.
  /// </summary>
  public static bool IsProject(string id) => throw null!;

  /// <summary>
  /// The feed of a search in an order; Relevance and Popularity read the same one.
  /// </summary>
  public CurseForgeFeed Feed(string search, CatalogSort sort) => throw null!;

  /// <summary>
  /// The file of a project as Resources shows it: its installable files as versions,
  /// each with one entry of the default variant for a server, as its package file has it
  /// (prot/lip-package.7.scd, "CurseForge"); and its description as its README.
  /// </summary>
  public Task<CatalogDetail> GetDetail(
      string id,
      CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// The projects of CurseForge that one search of Resources lists, in one order, read a
/// page of the search API at a time (prot/lip-tui.1.scd, "CurseForge"). A project is listed
/// when it is of a class whose content a server uses (CurseForgeCatalogClient.Classes) and
/// one of its latest files is installable (prot/lip-package.7.scd, "CurseForge").
/// </summary>
public sealed class CurseForgeFeed {
  // No public constructor.
  internal CurseForgeFeed() => throw null!;

  /// <summary>
  /// How many projects a page of the search API has at most.
  /// </summary>
  public const int PageSize = 50;

  /// <summary>
  /// How many projects the search API gives at most, from the first.
  /// </summary>
  public const int Limit = 10000;

  /// <summary>
  /// What was read.
  /// </summary>
  public CurseForgeListing Listing { get => throw null!; }

  /// <summary>
  /// Whether a page is being read.
  /// </summary>
  public bool Reading { get => throw null!; }

  /// <summary>
  /// Reads the next page, unless every one was; a call while a page is read waits for that
  /// one. Throws CatalogUnavailableException when the page cannot be read, which reads it
  /// again on the next call.
  /// </summary>
  public Task ReadNext(CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// What was read of CurseForge for Resources: the projects that it shows, in the order
/// CurseForge gave them, and whether every project of the order was read.
/// </summary>
public sealed record CurseForgeListing(IReadOnlyList<CatalogMod> Mods, bool Exhausted) {
  /// <summary>
  /// Nothing read yet.
  /// </summary>
  public static CurseForgeListing Empty { get; }
}

/// <summary>
/// A tag that groups other tags, as levimc.org/mods lists them first, with its names in English,
/// in Simplified Chinese and in Traditional Chinese.
/// </summary>
public sealed record FeaturedTag(
    string Id,
    string Label,
    string ZhHans,
    string ZhHant,
    IReadOnlyList<string> Aliases);

/// <summary>
/// Which versions of LeviLamina are for which versions of the game, as the file of LeviLamina in
/// the catalogue tells (prot/lip-catalog.7.scd, "Compatibility of the server"): a version of
/// LeviLamina is for the versions of the game that the range of its dependency on the game
/// contains, in an entry for a server of the platform of lip.
/// </summary>
public sealed class LoaderSupport {
  // No public constructor.
  internal LoaderSupport() => throw null!;

  /// <summary>
  /// The versions of LeviLamina that are for some version of the game, those that are not
  /// prereleases first, each in the order of the file.
  /// </summary>
  public IReadOnlyList<string> Versions => throw null!;

  /// <summary>
  /// Whether a version of the game has a version of LeviLamina.
  /// </summary>
  public bool Supports(SemVersion game) => throw null!;

  /// <summary>
  /// The same for a version of the game as text.
  /// </summary>
  public bool Supports(string game) => throw null!;
}

/// <summary>
/// Reads the catalogue (prot/lip-tui.1.scd, "Catalogue") with HTTPS GETs, whatever github_proxy
/// is.
///
/// With a cache, each file is kept on disk as the http-&lt;H&gt; entry of its URL, with an
/// http-&lt;H&gt;.meta entry that says when it was received and its validators: a file received or
/// validated less than ten minutes ago is read from the disk; an older one is revalidated with
/// If-None-Match and If-Modified-Since; one that cannot be read from the network is read from the
/// disk, however old.
///
/// What was read is kept in memory too, so that everything that shows the catalogue shares it:
/// index.json for ten minutes (StaleAfter), and the file of a mod as long, or until
/// index.json is read again. What could not be read is not kept: the next call reads again.
/// Calls that ask for a file while it is read share the one request. A call that is
/// cancelled stops waiting, and the request is abandoned once no call waits for it.
///
/// get reads the text at a URL: an HTTPS GET when not given. fetch sends a GET with the
/// validators given, and is made of get when not given. clock tells the time in milliseconds:
/// that of the system when not given; now tells the time of the day for the meta entries.
/// </summary>
public sealed class ModCatalogClient(
    Func<string, CancellationToken, Task<string>>? get = null,
    Func<long>? clock = null,
    Services.ICacheService? cache = null,
    Func<string, string?, string?, CancellationToken, Task<CatalogResponse>>? fetch = null,
    Func<DateTimeOffset>? now = null) {
  public const string BaseUrl = "https://levimc.org/api/v5/mods/";

  /// <summary>
  /// How long a file of the catalogue that was read is taken to be what the catalogue holds.
  /// </summary>
  public static readonly TimeSpan StaleAfter;

  /// <summary>
  /// The mods of the catalogue: what was read less than ten minutes ago, otherwise index.json
  /// as it is now. The same object is returned until index.json is read again.
  /// </summary>
  public Task<CatalogIndex> GetIndex(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Which versions of the game have a version of LeviLamina, as the file of LeviLamina in the
  /// catalogue tells: one request.
  /// </summary>
  public Task<LoaderSupport> GetLoaderSupport(
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The file of a mod: what was read less than ten minutes ago, and since index.json was
  /// last read, otherwise the file as it is now.
  /// </summary>
  public Task<CatalogDetail> GetDetail(
      string id,
      CancellationToken cancellationToken = default) => throw null!;
}
