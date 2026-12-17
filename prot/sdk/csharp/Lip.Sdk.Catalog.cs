// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Catalog (prot/lip-sdk.3.scd, "catalog").
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: every item of
// prot/lip-sdk.3.scd is declared here, and no public item outside it is part of the API
// (prot/lip-protocol.7.scd). What each operation does is defined by the pages of prot/ named in
// the doc comments.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task is asynchronous). A class none of whose constructors is part of the API lists an internal
// one, so that it gets no default one.

using Lip.Sdk.Host;
using Lip.Sdk.Versions;

namespace Lip.Sdk.Catalog;

/// <summary>
/// Operations and constants of the module catalog (prot/lip-sdk.3.scd, "catalog";
/// prot/lip-catalog.7.scd).
/// </summary>
public static class Catalog {
  /// <summary>
  /// The sort orders of a search: "relevance", "popularity", "updated", "newest".
  /// </summary>
  public static IReadOnlyList<string> Sorts { get; }

  /// <summary>
  /// The featured tags of the catalogue, with their aliases and localized labels.
  /// </summary>
  public static IReadOnlyList<FeaturedTag> FeaturedTags { get; }

  /// <summary>
  /// Opens a client of the catalogue for the environment of options, keeping cached files in the
  /// cache of host (prot/lip-catalog.7.scd, "Files").
  /// </summary>
  public static CatalogClient Open(CatalogOptions options, HostServices host) => throw null!;

  /// <summary>
  /// Searches, filters and sorts packages as levimc.org does.
  /// </summary>
  public static IReadOnlyList<Package> Search(IReadOnlyList<Package> packages, Query query) =>
      throw null!;

  /// <summary>
  /// Computes the filter facet values offered by packages.
  /// </summary>
  public static Facets Facets(IReadOnlyList<Package> packages) => throw null!;

  /// <summary>
  /// The categories of package ("mod", "modpack", "addon", "world", "library").
  /// </summary>
  public static IReadOnlyList<string> Categories(Package package) => throw null!;

  /// <summary>
  /// The license family of an SPDX license string.
  /// </summary>
  public static string LicenseFamily(string license) => throw null!;

  /// <summary>
  /// The offered variants of version for side and platform (prot/lip-catalog.7.scd, "Offered
  /// variants").
  /// </summary>
  public static IReadOnlyList<string> OfferedVariants(
      DetailVersion version,
      string side,
      string platform) => throw null!;

  /// <summary>
  /// The variant a launcher asks the engine for when installing variant of version of detail
  /// (prot/lip-catalog.7.scd, "Legacy client variants").
  /// </summary>
  public static string InstallVariant(Detail detail, string version, string variant) =>
      throw null!;

  /// <summary>
  /// The base variant of a legacy client variant ("client" -> "", "client_&lt;y&gt;" ->
  /// "&lt;y&gt;"); null for any other name (prot/lip-catalog.7.scd, "Legacy client variants").
  /// </summary>
  public static string? LegacyClientBase(string variant) => throw null!;

  /// <summary>
  /// Whether variant of version fits a server workspace with game and loader
  /// (prot/lip-catalog.7.scd, "Compatibility of the server").
  /// </summary>
  public static bool Fits(
      DetailVersion version,
      string variant,
      GameVersion? game,
      string? loader) => throw null!;

  /// <summary>
  /// Whether variant of version runs on client game with loaders (prot/lip-catalog.7.scd,
  /// "Compatibility of the client").
  /// </summary>
  public static bool RunsOn(
      DetailVersion version,
      string variant,
      GameVersion game,
      LoaderList? loaders) => throw null!;

  /// <summary>
  /// Decides what installing a variant from the catalogue does (prot/lip-catalog.7.scd,
  /// "Installing from the catalogue").
  /// </summary>
  public static InstallPlan Decide(PlanInput input) => throw null!;

  /// <summary>
  /// Picks the game and optional loader for setting up an instance or server
  /// (prot/lip-catalog.7.scd, "Setting up an instance"; prot/lip-setup.1.scd, "The game
  /// version"); null when none exists.
  /// </summary>
  public static SetupTarget? SetupTarget(
      IReadOnlyList<string> loaderRanges,
      IReadOnlyList<string> gameRanges,
      LoaderList? loaders,
      IReadOnlyList<GameVersion> games) => throw null!;
}

/// <summary>
/// Options for opening a CatalogClient (prot/lip-sdk.3.scd, "catalog"). BaseUrl defaults to
/// https://levimc.org/api/v5/mods/; MaxAge is in seconds (600 by default).
/// </summary>
public sealed record CatalogOptions(
    string Side,
    string Platform,
    Uri? BaseUrl = null,
    int MaxAge = 600);

/// <summary>
/// A client of the levimc.org catalogue (prot/lip-sdk.3.scd, "catalog"; prot/lip-catalog.7.scd).
/// </summary>
public sealed class CatalogClient {
  internal CatalogClient() => throw null!;

  public Uri BaseUrl { get; }

  public string Side { get; }

  public string Platform { get; }

  public int MaxAge { get; }

  /// <summary>
  /// Reads index.json and the files of its mods; stale is true when served from cache on failure.
  /// </summary>
  public Task<CatalogIndex> LoadAsync(bool refresh, CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Reads the file of the mod id; throws LipException (ERR_PKG_NOT_FOUND) when missing.
  /// </summary>
  public Task<Detail> DetailAsync(string id, CancellationToken cancellationToken = default) =>
      throw null!;

  /// <summary>
  /// Reads popularity statistics for all mods in index.json (prot/lip-catalog.7.scd,
  /// "Popularity").
  /// </summary>
  public Task<IReadOnlyDictionary<string, Stats>> StatsAsync(
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Lists the versions from the catalogue file of id for a user interface (prot/lip-sdk.3.scd,
  /// "Version lists").
  /// </summary>
  public Task<IReadOnlyList<string>> VersionListAsync(
      string id,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Lists the builds of the game for side and platform (prot/lip-sdk.3.scd, "Game versions").
  /// </summary>
  public Task<IReadOnlyList<GameVersion>> GameVersionsAsync(
      string side,
      string platform,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Reads the client loader list from the file of LeviLamina (prot/lip-catalog.7.scd,
  /// "Compatibility of the client").
  /// </summary>
  public Task<LoaderList> LoaderListAsync(CancellationToken cancellationToken = default) =>
      throw null!;
}

/// <summary>
/// A loaded catalogue index (prot/lip-sdk.3.scd, "catalog").
/// </summary>
public sealed record CatalogIndex(
    IReadOnlyList<Package> Packages,
    DateTimeOffset Fetched,
    bool Stale);

/// <summary>
/// Popularity statistics of a mod (prot/lip-catalog.7.scd, "Popularity").
/// </summary>
public sealed record Stats(long Stars, long? Downloads, double Percentile, long Heat);

/// <summary>
/// The client loader list mapping client game builds to LeviLamina versions
/// (prot/lip-catalog.7.scd, "Compatibility of the client").
/// </summary>
public sealed class LoaderList {
  internal LoaderList() => throw null!;

  /// <summary>
  /// The LeviLamina versions listed for game, in file order.
  /// </summary>
  public IReadOnlyList<string> Versions(string game) => throw null!;

  /// <summary>
  /// The game builds in the loader list.
  /// </summary>
  public IReadOnlyList<string> Games() => throw null!;
}

/// <summary>
/// A mod of the catalogue as a client reads it (prot/lip-catalog.7.scd, "Members").
/// </summary>
public sealed record Package(
    string Identifier,
    string Name,
    string Description,
    string Owner,
    string Url,
    string? License,
    string LicenseFamily,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Side,
    IReadOnlyList<string> Platform,
    IReadOnlyDictionary<string, string> Deps,
    long Stars,
    long? Downloads,
    double Percentile,
    long Heat,
    string Updated,
    string Created,
    long RequiredBy,
    IReadOnlyList<string> Kinds,
    bool Modpack,
    Games? Games,
    IReadOnlyList<string> Versions,
    IReadOnlyList<Variant> Variants,
    string PreferredVariant,
    IReadOnlyList<Readme> Readmes);

/// <summary>
/// The file of a mod (prot/lip-catalog.7.scd, "Members").
/// </summary>
public sealed record Detail(
    string Id,
    string Name,
    string Description,
    string Owner,
    string Url,
    string Repository,
    string? License,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Side,
    IReadOnlyList<string> Platform,
    IReadOnlyDictionary<string, string> Deps,
    long Stars,
    long? Downloads,
    string Updated,
    string Created,
    long RequiredBy,
    IReadOnlyList<string> Kinds,
    Games? Games,
    DetailLatest? Latest,
    IReadOnlyDictionary<string, DetailDependency> Dependencies,
    IReadOnlyList<DetailVersion> Versions,
    IReadOnlyList<Readme> Readmes);

/// <summary>
/// The latest version and variant offered by a mod file (prot/lip-catalog.7.scd, "Members").
/// </summary>
public sealed record DetailLatest(string Version, string Variant);

/// <summary>
/// A dependency entry in a mod file's dependencies map (prot/lip-catalog.7.scd, "Members").
/// </summary>
public sealed record DetailDependency(string Id, string Name, string Owner, string Url);

/// <summary>
/// One version in a mod file (prot/lip-catalog.7.scd, "Members").
/// </summary>
public sealed record DetailVersion(
    string Version,
    int? Format,
    string Released,
    IReadOnlyDictionary<string, IReadOnlyList<Entry>> Variants,
    Games? Games,
    IReadOnlyList<string> ClientBuilds);

/// <summary>
/// One entry of a variant in a mod file (prot/lip-catalog.7.scd, "Members").
/// </summary>
public sealed record Entry(string Side, string Platform, IReadOnlyDictionary<string, string> Deps);

/// <summary>
/// Game versions per side derived by the catalogue (prot/lip-catalog.7.scd, "Games").
/// </summary>
public sealed record Games(IReadOnlyList<string>? Server, IReadOnlyList<string>? Client);

/// <summary>
/// A localized README of a mod (prot/lip-catalog.7.scd, "Members").
/// </summary>
public sealed record Readme(string Lang, string Text);

/// <summary>
/// An offered variant of a package with its versions (prot/lip-catalog.7.scd, "Offered
/// variants").
/// </summary>
public sealed record Variant(
    string Key,
    string PackageArgument,
    IReadOnlyList<VariantVersion> Versions);

/// <summary>
/// One version of an offered variant with its resolved dependency ranges
/// (prot/lip-catalog.7.scd, "Installing from the catalogue").
/// </summary>
public sealed record VariantVersion(
    string Version,
    bool Prerelease,
    IReadOnlyDictionary<string, string> Deps,
    IReadOnlyList<string> LoaderRanges,
    IReadOnlyList<string> GameRanges,
    IReadOnlyList<string>? Games,
    bool Modpack);

/// <summary>
/// Search, filter and sort criteria for Catalog.Search (prot/lip-sdk.3.scd, "catalog").
/// </summary>
public sealed record Query(
    string Text,
    IReadOnlyList<string> Category,
    IReadOnlyList<string> GameVersions,
    Facet Tags,
    IReadOnlyList<string> License,
    IReadOnlyList<string> Deps,
    IReadOnlyList<string> Authors,
    string? LoaderVersion,
    LoaderList? Loaders,
    string Sort);

/// <summary>
/// Included and excluded values of a tag filter.
/// </summary>
public sealed record Facet(IReadOnlyList<string> Include, IReadOnlyList<string> Exclude);

/// <summary>
/// Available filter values across a list of packages (prot/lip-sdk.3.scd, "catalog").
/// </summary>
public sealed record Facets(
    IReadOnlyList<string> Category,
    IReadOnlyList<string> GameVersions,
    IReadOnlyList<string> Tags,
    IReadOnlyList<LicenseFacet> License,
    IReadOnlyList<string> Deps,
    IReadOnlyList<string> Authors);

/// <summary>
/// A license family and its SPDX license identifiers.
/// </summary>
public sealed record LicenseFacet(string Family, IReadOnlyList<string> Ids);

/// <summary>
/// A featured tag with its aliases and localized labels ("en", "zh-Hans", "zh-Hant").
/// </summary>
public sealed record FeaturedTag(
    string Id,
    IReadOnlyList<string> Aliases,
    IReadOnlyDictionary<string, string> Labels);

/// <summary>
/// Input to Catalog.Decide (prot/lip-catalog.7.scd, "Installing from the catalogue").
/// </summary>
public sealed record PlanInput(
    Variant Variant,
    string? Version,
    GameVersion? Game,
    LoaderList? Loaders,
    InstallState Loader,
    InstallState Package,
    string? LoaderVersion);

/// <summary>
/// The installed state of a package or loader in a workspace.
/// </summary>
public sealed record InstallState(
    bool Installed,
    bool Explicit,
    string? Version,
    string? Error);

/// <summary>
/// The install decision returned by Catalog.Decide (prot/lip-catalog.7.scd, "Installing from
/// the catalogue"): Action is "install", "upgrade", "downgrade", "mark" or "reinstall", and
/// Blocker is an ErrorCodes constant or null.
/// </summary>
public sealed record InstallPlan(
    string? Version,
    bool NeedsLoader,
    IReadOnlyList<string> LoaderChoices,
    string? LoaderVersion,
    bool LoaderDowngrade,
    string Action,
    string? Blocker);

/// <summary>
/// The game and optional loader version chosen by Catalog.SetupTarget.
/// </summary>
public sealed record SetupTarget(GameVersion Game, string? Loader);
