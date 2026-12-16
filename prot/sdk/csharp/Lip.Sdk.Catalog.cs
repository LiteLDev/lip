// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Catalog.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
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
using Lip.Sdk.Infrastructure;
using Lip.Sdk.CurseForge;
using Lip.Sdk.Ids;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Versions;
using Semver;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;

namespace Lip.Sdk.Catalog;

/// <summary>
/// One entry of a variant of a version of a mod: what the variant is built for, and the
/// packages that it depends on, by their ids, with the range of each. Variant is "" for the
/// default variant.
/// </summary>
public sealed record CatalogBuild(
    string Variant,
    string Side,
    string Platform,
    IReadOnlyDictionary<string, string> Dependencies) {
  /// <summary>
  /// Whether "deps" of the entry has the fake dependency "@modpack" (prot/lip-package.7.scd,
  /// "Dependency kinds").
  /// </summary>
  public bool Modpack { get; init; }

  /// <summary>
  /// Whether the entry has the fake dependency "@library", as written or by the transitional
  /// rule (DependencyKinds.HasLibrary). A mark only.
  /// </summary>
  public bool Library { get; init; }
}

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
/// A version of a variant of a mod for one side and platform, as a launcher plans with it:
/// what its entries for them depend on. LoaderRanges are the ranges of its dependencies on
/// LeviLamina; GameRanges those of its dependencies on the game (virtual dependencies,
/// prot/lip-package.7.scd, "Dependency kinds"); OtherDependencies the rest. Games are the
/// versions of the game (a.b.c) that the catalogue derives for the side, empty when it gives
/// none.
/// </summary>
public sealed record CatalogFile(
    string Version,
    bool Prerelease,
    IReadOnlyDictionary<string, string> Dependencies,
    IReadOnlyList<string> LoaderRanges,
    IReadOnlyList<string> GameRanges,
    IReadOnlyDictionary<string, string> OtherDependencies,
    IReadOnlyList<string> Games,
    bool Modpack) {
  /// <summary>
  /// Whether LoaderRanges and GameRanges were inherited along the dependencies of a version
  /// that declares none of its own (CatalogVariants.Of with a lookup).
  /// </summary>
  public bool Inherited { get; init; }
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
  /// What the latest version of the mod is, as index.json says with "kinds": "modpack" alone,
  /// else any of "mod", "addon" (behavior or resource packs) and "world", in the order of
  /// CatalogQuery.Categories, and "library" besides them when the latest version has
  /// "@library", as written or by the transitional rule (DependencyKinds.HasLibrary); without
  /// any but "library", "mod" too. Empty for a project of CurseForge.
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
/// Thrown when the catalogue has no file of a mod (a status 404). Code is the error code
/// (prot/lip-sdk.3.scd): ERR_PKG_NOT_FOUND.
/// </summary>
public sealed class CatalogNotFoundException : CatalogUnavailableException {
  // No public constructor.
  internal CatalogNotFoundException() => throw null!;

  public const string PackageNotFound = "ERR_PKG_NOT_FOUND";

  public string Code { get; }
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
  /// (behavior or resource packs), world and library (a prerequisite library)
  /// (CatalogMod.Kinds).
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
/// A variant of a mod for one side and platform: its key ("" for the default variant), the
/// package argument that names it, and its versions that have an entry for them, newest first
/// by SemVer precedence.
/// </summary>
public sealed record CatalogVariant(
    string Key,
    string PackageArgument,
    IReadOnlyList<CatalogFile> Files) {
  /// <summary>
  /// The versions of the variant, newest first.
  /// </summary>
  public IReadOnlyList<string> Versions => throw null!;

  /// <summary>
  /// The ranges of the dependencies on LeviLamina of its versions, each once.
  /// </summary>
  public IReadOnlyList<string> LoaderRanges => throw null!;
}

/// <summary>
/// The variants of a mod that a launcher or lip installs (prot/lip-catalog.7.scd, "Offered
/// variants" and "Installing from the catalogue").
/// </summary>
public static class CatalogVariants {
  /// <summary>
  /// The id of LeviLamina.
  /// </summary>
  public const string LeviLamina = "github.com/LiteLDev/LeviLamina";

  /// <summary>
  /// Whether a key of "deps" (or an id or identity) names LeviLamina, whatever its variant.
  /// </summary>
  public static bool IsLeviLamina(string key) => throw null!;

  /// <summary>
  /// The variants of a file of the catalogue that some version offers for side and platform
  /// (CatalogVersion.OfferedVariants), in the order of a launcher ("client", "", then the others
  /// by name), each with the versions that have an entry for side and platform.
  ///
  /// With lookup, which gives the file of the catalogue of a package id (null for none), a
  /// version that has no games and depends neither on LeviLamina nor on the game, but on other
  /// mods, inherits the ranges of its dependencies: breadth-first along them, in the order of
  /// their keys, each package once, to a depth of 8, each dependency counts with the newest of
  /// its versions in the range, and one that declares ranges is not walked further.
  /// </summary>
  public static IReadOnlyList<CatalogVariant> Of(
      CatalogDetail detail,
      string side,
      string platform,
      Func<string, CatalogDetail?>? lookup = null) => throw null!;

  /// <summary>
  /// What the entries of a variant of a version for side and platform depend on; null when it
  /// has none for them.
  /// </summary>
  public static CatalogFile? FileOf(
      CatalogVersion version,
      string variant,
      string side,
      string platform) => throw null!;

  /// <summary>
  /// The variant to install of a file of the catalogue for side and platform. For a version
  /// named that the file has, the first variant it offers. Otherwise, for the server, the
  /// variant that lip offers first; for the client, the first variant of the newest version
  /// that offers any. Null when there is none.
  /// </summary>
  public static string? ChooseVariant(
      CatalogDetail detail,
      string? version,
      string side,
      string platform) => throw null!;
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
  /// The versions of the game, a.b.c, that the version runs on as a client ("games": {
  /// "client": [...] }); null when the file does not say.
  /// </summary>
  public IReadOnlyList<string>? ClientGames { get; init; }

  /// <summary>
  /// The builds of the client, as Mojang writes them, that the version runs on ("builds": {
  /// "client": [...] }); null when the file does not say. Those of LeviLamina make the loader
  /// list (LoaderDb).
  /// </summary>
  public IReadOnlyList<string>? ClientBuilds { get; init; }

  /// <summary>
  /// The names of the variants of the version in the order of the file, those without entries
  /// included; empty when the file lists no variants.
  /// </summary>
  public IReadOnlyList<string> VariantNames { get => throw null!; init => throw null!; }

  /// <summary>
  /// The offered variants of the version for a side (prot/lip-catalog.7.scd, "Offered
  /// variants"), with an entry for platform too when it is not "": for the server, as lip
  /// offers them (Variants); for the client, as a launcher offers them: the variants with an
  /// entry for a client, "client" first, then "", then the others by name.
  /// </summary>
  public IReadOnlyList<string> OfferedVariants(string side, string platform = "") => throw null!;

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
/// A version of the game of a side and a platform: the build as its file of levimc.org writes
/// it, and whether it is a preview.
/// </summary>
public sealed record GameVersionEntry(string Version, bool Preview);

/// <summary>
/// The lists of versions of the game on levimc.org (prot/lip-package.7.scd, "Game versions";
/// prot/lip-catalog.7.scd, "Versions of the client"): the builds of the server from mc/bds, and
/// the versions of the client from mc/gdk (win-x64) and mc/android (android-arm64,
/// android-arm, android-x64 and android-x86). ModCatalogClient.GetGameVersionsAsync reads them.
/// </summary>
public static class GameVersionLists {
  /// <summary>
  /// The directory of the lists.
  /// </summary>
  public const string BaseUrl = "https://levimc.org/api/v5/mc/";

  /// <summary>
  /// The builds of the server, by "server/&lt;platform&gt;".
  /// </summary>
  public const string BdsUrl = BaseUrl + "bds/versions/index.json";

  /// <summary>
  /// The versions of the client for win-x64.
  /// </summary>
  public const string GdkUrl = BaseUrl + "gdk/versions/index.json";

  /// <summary>
  /// The versions of the client for Android, by ABI.
  /// </summary>
  public const string AndroidUrl = BaseUrl + "android/versions/index.json";

  /// <summary>
  /// The URL of the list of a side ("server" or "client") and a platform, compared ASCII
  /// case-insensitively; null for a pair that has no list.
  /// </summary>
  public static string? UrlOf(string side, string platform) => throw null!;

  /// <summary>
  /// The versions of the game of a side and a platform read from its list, json: in the order
  /// of the list, leaving out what is not a build of the game (GameVersions.IsGame) and builds
  /// equal to one before them (GameVersions.GamesEqual). For the server, the strings of
  /// "server/&lt;platform&gt;", none a preview; for the client on win-x64, "release", then
  /// "preview" (previews); on Android, the member of the ABI of the platform, a preview when
  /// "beta" is exactly true. A document that is not a JSON object, or a pair without a list,
  /// has none.
  /// </summary>
  public static IReadOnlyList<GameVersionEntry> Parse(
      string side,
      string platform,
      string json) => throw null!;

  /// <summary>
  /// The versions of the game a launcher can set up for an instance (prot/lip-catalog.7.scd,
  /// "Setting up an instance"): those that are not previews, in their order.
  /// </summary>
  public static IReadOnlyList<string> SetupGames(IEnumerable<GameVersionEntry> versions) => throw null!;

  /// <summary>
  /// Whether a game of the loader list can be set up: it equals one of versions that is not a
  /// preview (SetupGames). It is the available of InstallPlanner.SetupTargetOf.
  /// </summary>
  public static Func<string, bool> CanSetUp(IEnumerable<GameVersionEntry> versions) => throw null!;

  /// <summary>
  /// The game versions of builds (prot/lip-package.7.scd, "Game versions"): the release and
  /// the patch of each, each once, from the highest SemVer precedence to the lowest, each with
  /// the first of the builds that has it.
  /// </summary>
  public static IReadOnlyList<GameVersionBuild> GameVersionsOf(
      IEnumerable<GameVersionEntry> builds) => throw null!;
}

/// <summary>
/// A game version (a release or a patch) with the build that has it.
/// </summary>
public sealed record GameVersionBuild(string Version, string Build);

/// <summary>
/// The decision for one install (InstallPlanner.Decide). Blocker is the code of what keeps the
/// install from running (InstallPlanner.Block*), null when nothing does.
/// </summary>
public sealed record InstallPlan {
  public string Version { get; init; }

  public CatalogFile? File { get; init; }

  public bool RequiresLoader { get; init; }

  public bool GameCompatible { get; init; }

  public IReadOnlyList<string> SupportedGames { get; init; }

  public bool LoaderCompatible { get; init; }

  public bool NeedsLoader { get; init; }

  public bool ReplacesLoader { get; init; }

  public bool LoaderDowngrade { get; init; }

  public IReadOnlyList<string> LoaderOptions { get; init; }

  public string LoaderVersion { get; init; }

  public string InstalledLoader { get; init; }

  public string Action { get; init; }

  public string InstalledVersion { get; init; }

  public string? Blocker { get; init; }
}

/// <summary>
/// What deciding an install needs (InstallPlanner.Decide). Version is the version asked for,
/// "" for the newest that the game of the instance supports, else the newest; GameVersion the
/// build of the game of the instance; Db the loader list, null when it cannot be read; Loader
/// and Package the states of LeviLamina and of the package; LoaderVersion the version of
/// LeviLamina asked for, "" for the default.
/// </summary>
public sealed record InstallPlanInput(
    CatalogVariant Variant,
    string Version = "",
    string GameVersion = "",
    LoaderDb? Db = null,
    InstallState? Loader = null,
    InstallState? Package = null,
    string LoaderVersion = "");

/// <summary>
/// Installing from the catalogue (prot/lip-catalog.7.scd, "Installing from the catalogue" and
/// "Setting up an instance"): what a launcher installs for a variant of a mod, with which
/// LeviLamina, and the game and LeviLamina of a new instance for a modpack. The SDK installs no
/// game: the host sets up what SetupTargetOf names.
/// </summary>
public static class InstallPlanner {
  public const string ActionInstall = "install";

  public const string ActionUpgrade = "upgrade";

  public const string ActionDowngrade = "downgrade";

  public const string ActionReinstall = "reinstall";

  public const string ActionPromote = "promote";

  public const string BlockLoaderDbUnavailable = "ERR_FETCH_LL_DB";

  public const string BlockGameUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED";

  public const string BlockLoaderCheckFailed = "ERR_PKG_QUERY_FAILED";

  public const string BlockNoCompatibleLoader = "ERR_LL_NO_COMPATIBLE_VERSION";

  public const string BlockLoaderVersionInvalid = "ERR_LL_VERSION_UNSUPPORTED";

  public const string BlockVersionNotFound = "ERR_PKG_VERSION_NOT_FOUND";

  /// <summary>
  /// What installing a version of a variant means for an instance.
  /// </summary>
  public static InstallPlan Decide(InstallPlanInput input) => throw null!;

  /// <summary>
  /// The version an update of a variant installs on an instance of the build game: the version
  /// Decide picks, or null when no version runs on it. Without the game or the loader list, the
  /// newest stable version, else the newest.
  /// </summary>
  public static string? UpdateTarget(CatalogVariant variant, string game, LoaderDb? db) => throw null!;

  /// <summary>
  /// The game and the LeviLamina of a new instance on which a version with the LeviLamina
  /// ranges ranges and the game ranges gameRanges runs (prot/lip-catalog.7.scd, "Setting up an
  /// instance"). With LeviLamina ranges: the first pair found by searching the versions of
  /// LeviLamina of db that satisfy them, stable ones first and then newest first, and taking
  /// for each the newest game db has it for that satisfies every game range and that available
  /// accepts (null accepts every one). With game ranges only: the newest of games that
  /// satisfies every one of them, and no LeviLamina. Null when there is none.
  /// </summary>
  public static SetupTarget? SetupTargetOf(
      IReadOnlyCollection<string> ranges,
      IReadOnlyCollection<string> gameRanges,
      LoaderDb? db,
      IEnumerable<string> games,
      Func<string, bool>? available = null) => throw null!;

  /// <summary>
  /// The game of a new instance for a version that depends on the game with the ranges
  /// gameRanges and on no LeviLamina: the newest of games that satisfies every one of them.
  /// Null when there are no ranges or no such game.
  /// </summary>
  public static string? GameSetupTarget(
      IReadOnlyCollection<string> gameRanges,
      IEnumerable<string> games) => throw null!;

  /// <summary>
  /// The builds of the game of db, the newest first, that have a version of LeviLamina in one
  /// of ranges.
  /// </summary>
  public static IReadOnlyList<string> SupportedGameVersions(
      IReadOnlyCollection<string> ranges,
      LoaderDb db) => throw null!;
}

/// <summary>
/// The state of a package in the workspace of an instance: whether it is installed, explicitly,
/// at which version, and why it could not be queried ("" when it could).
/// </summary>
public sealed record InstallState(
    bool Installed = false,
    bool Explicit = false,
    string InstalledVersion = "",
    string Error = "");

/// <summary>
/// Legacy client variants (prot/lip-catalog.7.scd, "Legacy client variants"). A release read
/// from a tooth.json keeps its client build in "client", or in "client_&lt;y&gt;" next to
/// "&lt;y&gt;"; the catalogue folds them. Installing such a release, a launcher asks for its
/// legacy client variant (InstallVariant); a launcher never shows one (DisplayIdentity).
/// </summary>
public static class LegacyVariants {
  /// <summary>
  /// The variant a legacy client variant stands for ("client" is "", "client_&lt;y&gt;" is
  /// "&lt;y&gt;"); null for any other name.
  /// </summary>
  public static string? Base(string name) => throw null!;

  /// <summary>
  /// The legacy client variant of a variant ("" is "client", "&lt;y&gt;" is
  /// "client_&lt;y&gt;").
  /// </summary>
  public static string Legacy(string variant) => throw null!;

  /// <summary>
  /// A variant name as a launcher shows it: a legacy client variant as its base.
  /// </summary>
  public static string FoldName(string name) => throw null!;

  /// <summary>
  /// Whether two variant names are the same variant once legacy client variants are folded.
  /// </summary>
  public static bool Same(string a, string b) => throw null!;

  /// <summary>
  /// An identity as a launcher shows it: without a leading levimc.internal/,
  /// "&lt;id&gt;#client" as "&lt;id&gt;", "&lt;id&gt;#client_&lt;y&gt;" as "&lt;id&gt;#&lt;y&gt;".
  /// </summary>
  public static string DisplayIdentity(string identity) => throw null!;

  /// <summary>
  /// A message as a launcher shows it: every levimc.internal/ left out.
  /// </summary>
  public static string DisplayText(string message) => throw null!;

  /// <summary>
  /// The variant a launcher asks for when it installs variant of the version version of the
  /// file detail: for a version that is not of format 4, its legacy client variant, falling
  /// back to variant; unless the version has a variant of that name, or variant is itself a
  /// legacy client variant. A version that detail does not have (or no detail) is asked for as
  /// named, and so is one of format 4.
  /// </summary>
  public static VariantRequest InstallVariant(
      CatalogDetail? detail,
      string version,
      string variant) => throw null!;
}

/// <summary>
/// The loader list (prot/lip-catalog.7.scd, "Compatibility of the client"): the versions of
/// LeviLamina for each build of the client, as the file of LeviLamina in the catalogue tells.
/// </summary>
public sealed class LoaderDb {
  /// <summary>
  /// An empty list.
  /// </summary>
  public LoaderDb() => throw null!;

  /// <summary>
  /// A list of the games given, each with its versions of LeviLamina in order.
  /// </summary>
  public LoaderDb(IEnumerable<KeyValuePair<string, IReadOnlyList<string>>> games) => throw null!;

  /// <summary>
  /// Each build of the client, as the file writes it, with its versions of LeviLamina in the
  /// order of the file.
  /// </summary>
  public IReadOnlyDictionary<string, IReadOnlyList<string>> Games => throw null!;

  /// <summary>
  /// Whether the list has no game.
  /// </summary>
  public bool IsEmpty => throw null!;

  /// <summary>
  /// The loader list of the file of LeviLamina: for each version, in the order of the file,
  /// each client build of it that is a build of the game is a game, as the file writes it,
  /// that has the version, each version once. No file gives an empty list.
  /// </summary>
  public static LoaderDb Of(CatalogDetail? loader) => throw null!;

  /// <summary>
  /// The versions of LeviLamina for a build of the client: those of the games equal to it
  /// (GameVersions.GamesEqual), each once, in the order of the list; none when there are none
  /// or game is not a build.
  /// </summary>
  public IReadOnlyList<string> Versions(string game) => throw null!;

  /// <summary>
  /// Whether LeviLamina has a version for a build of the client.
  /// </summary>
  public bool Supports(string game) => throw null!;

  /// <summary>
  /// The games of the list, the newest first.
  /// </summary>
  public IReadOnlyList<string> GameVersions() => throw null!;

  /// <summary>
  /// The game of the list that spec names: "latest" (the newest), an equal game, else the
  /// newest game that spec names on dotted boundaries; null when none.
  /// </summary>
  public string? ResolveGame(string spec) => throw null!;
}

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
  public Task<CatalogIndex> GetIndexAsync(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Which versions of the game have a version of LeviLamina, as the file of LeviLamina in the
  /// catalogue tells: one request.
  /// </summary>
  public Task<LoaderSupport> GetLoaderSupportAsync(
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The loader list (prot/lip-catalog.7.scd, "Compatibility of the client"), as the file of
  /// LeviLamina in the catalogue tells: one request.
  /// </summary>
  public Task<LoaderDb> GetLoaderDbAsync(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The versions the catalogue lists for a package (prot/lip-catalog.7.scd): the "version" of
  /// each of "versions" of its file, https://levimc.org/api/v5/mods/&lt;id&gt;/index.json, in the
  /// order of the file, through the cache as GetDetailAsync reads it. A read for user
  /// interfaces: what a package resolves to comes from its source, not from this list. Throws
  /// CatalogNotFoundException (ERR_PKG_NOT_FOUND) when the catalogue has no file of it, and
  /// CatalogUnavailableException when it cannot be read.
  /// </summary>
  public Task<IReadOnlyList<string>> GetVersionsAsync(
      string id,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The versions of the game of a side ("server" or "client") and a platform
  /// (prot/lip-package.7.scd, "Game versions"), read from the list of levimc.org that
  /// GameVersionLists.UrlOf names, through the cache as the files of the catalogue are; none,
  /// without a request, for a pair without a list. Throws CatalogUnavailableException when the
  /// list cannot be read.
  /// </summary>
  public Task<IReadOnlyList<GameVersionEntry>> GetGameVersionsAsync(
      string side,
      string platform,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The file of a mod: what was read less than ten minutes ago, and since index.json was
  /// last read, otherwise the file as it is now.
  /// </summary>
  public Task<CatalogDetail> GetDetailAsync(
      string id,
      CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// The game and the LeviLamina of a new instance on which a version runs
/// (InstallPlanner.SetupTargetOf): Loader is null when no LeviLamina is set up.
/// </summary>
public sealed record SetupTarget(string Game, string? Loader);

/// <summary>
/// The variant a launcher asks the package engine for (LegacyVariants.InstallVariant): Variant,
/// and whether to ask for the variant installed instead when the release has no variant Variant
/// (Fallback).
/// </summary>
public sealed record VariantRequest(string Variant, bool Fallback);
