using System.Globalization;
using System.IO.Abstractions;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flurl.Http;
using Lip.Cli.Internal;
using Lip.Sdk;
using Lip.Sdk.Host;
using Lip.Sdk.Versions;
using Semver;
using GameVersions = Lip.Cli.Internal.CliGameVersions;

namespace Lip.Cli.Modules.Catalog;

/// Operations and constants of the module catalog (protocol/lip-sdk.3.scd, "catalog";
/// protocol/lip-catalog.7.scd).
public static class Catalog {
  internal static readonly Uri DefaultBaseUrl = new("https://levimc.org/api/v5/mods/");

  /// The sort orders of a search: "relevance", "popularity", "updated", "newest".
  public static IReadOnlyList<string> Sorts { get; } = [
    "relevance",
    "popularity",
    "updated",
    "newest",
  ];

  /// The featured tags of the catalogue, with their aliases and localized labels.
  public static IReadOnlyList<FeaturedTag> FeaturedTags { get; } = [
    .. CatalogQuery.FeaturedTags.Select(t => new FeaturedTag(
        t.Id,
        t.Aliases,
        new Dictionary<string, string>(StringComparer.Ordinal) {
          ["en"] = t.Label,
          ["zh-Hans"] = t.ZhHans,
          ["zh-Hant"] = t.ZhHant,
        })),
  ];

  private static readonly Dictionary<string, FeaturedTag> s_featuredByAlias = FeaturedTags
      .SelectMany(tag => tag.Aliases.Append(tag.Id).Select(alias => (alias, tag)))
      .ToDictionary(pair => pair.alias, pair => pair.tag, StringComparer.Ordinal);

  private static readonly HashSet<string> s_hiddenTags = new(StringComparer.Ordinal) {
    "levilamina", "ll", "mod", "plugin", "native", "client", "server", "minecraft-bedrock",
  };

  private static readonly string[] s_licenseFamilyOrder = [
    "permissive", "weak-copyleft", "copyleft", "other", "none",
  ];

  /// Opens a client of the catalogue for the environment of options, keeping cached files in the
  /// cache of host (protocol/lip-catalog.7.scd, "Files").
  public static CatalogClient Open(CatalogOptions options, HostServices host) {
    ArgumentNullException.ThrowIfNull(options);
    ArgumentNullException.ThrowIfNull(host);
    ArgumentNullException.ThrowIfNull(host.Environment);
    if (options.Side is not ("server" or "client")) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"'{options.Side}' is not a valid side: it must be \"server\" or \"client\".");
    }

    Uri baseUrl = options.BaseUrl ?? DefaultBaseUrl;
    if (!baseUrl.AbsoluteUri.EndsWith('/')) {
      baseUrl = new Uri(baseUrl.AbsoluteUri + "/");
    }

    int maxAge = options.MaxAge > 0 ? options.MaxAge : 600;
    return new CatalogClient(baseUrl, options.Side, options.Platform, maxAge, host);
  }

  /// Searches, filters and sorts packages as levimc.org does.
  public static IReadOnlyList<Package> Search(IReadOnlyList<Package> packages, Query query) {
    ArgumentNullException.ThrowIfNull(packages);
    ArgumentNullException.ThrowIfNull(query);
    IReadOnlyDictionary<Package, int>? scores = ScorePackages(packages, query.Text);
    List<(Package Pkg, int Order, int Score)> matches = [];
    for (int i = 0; i < packages.Count; i++) {
      Package pkg = packages[i];
      int score = 0;
      if ((scores is null || scores.TryGetValue(pkg, out score)) && MatchesQuery(pkg, query)) {
        matches.Add((pkg, i, score));
      }
    }

    IOrderedEnumerable<(Package Pkg, int Order, int Score)> ordered = query.Sort switch {
      "popularity" => matches
          .OrderBy(m => m.Pkg.Percentile)
          .ThenByDescending(m => ParseTime(m.Pkg.Updated)),
      "updated" => matches
          .OrderByDescending(m => ParseTime(m.Pkg.Updated))
          .ThenBy(m => m.Pkg.Percentile),
      "newest" => matches
          .OrderByDescending(m => ParseTime(m.Pkg.Created))
          .ThenBy(m => m.Pkg.Percentile),
      _ => matches
          .OrderByDescending(m => m.Score)
          .ThenBy(m => m.Order),
    };
    return [
      .. ordered
          .ThenBy(m => m.Pkg.Identifier.ToLowerInvariant(), StringComparer.Ordinal)
          .Select(m => m.Pkg),
    ];
  }

  /// Computes the filter facet values offered by packages.
  public static Facets Facets(IReadOnlyList<Package> packages) {
    ArgumentNullException.ThrowIfNull(packages);
    HashSet<string> categoriesPresent = new(StringComparer.Ordinal);
    HashSet<string> gameVersions = new(StringComparer.Ordinal);
    Dictionary<string, int> tagCounts = new(StringComparer.Ordinal);
    Dictionary<string, HashSet<string>> licensesByFamily = new(StringComparer.Ordinal);
    Dictionary<string, int> depCounts = new(StringComparer.Ordinal);
    Dictionary<string, int> authorCounts = new(StringComparer.Ordinal);

    foreach (Package pkg in packages) {
      foreach (string category in Categories(pkg)) {
        categoriesPresent.Add(category);
      }

      if (pkg.Games is { } games) {
        foreach (string g in (games.Server ?? []).Concat(games.Client ?? [])) {
          if (!string.IsNullOrEmpty(g)) {
            gameVersions.Add(g);
          }
        }
      }

      foreach (string tag in DisplayTags(pkg.Tags)) {
        tagCounts[tag] = tagCounts.GetValueOrDefault(tag) + 1;
      }

      string family = string.IsNullOrEmpty(pkg.LicenseFamily)
          ? LicenseFamily(pkg.License ?? "")
          : pkg.LicenseFamily;
      if (!licensesByFamily.TryGetValue(family, out HashSet<string>? ids)) {
        licensesByFamily[family] = ids = new HashSet<string>(StringComparer.Ordinal);
      }

      if (!string.IsNullOrEmpty(pkg.License)) {
        ids.Add(pkg.License);
      }

      HashSet<string> seenDeps = new(StringComparer.Ordinal);
      foreach (string dep in pkg.Deps.Keys) {
        string depKey = CatalogQuery.DependencyKey(dep);
        if (seenDeps.Add(depKey)) {
          depCounts[depKey] = depCounts.GetValueOrDefault(depKey) + 1;
        }
      }

      if (!string.IsNullOrEmpty(pkg.Owner)) {
        authorCounts[pkg.Owner] = authorCounts.GetValueOrDefault(pkg.Owner) + 1;
      }
    }

    List<string> orderedCategories = [
      .. CatalogQuery.Categories.Select(c => c.Id).Where(categoriesPresent.Contains),
    ];
    List<string> orderedGames = [
      .. gameVersions.OrderByDescending(VersionSortKey, StringComparer.Ordinal),
    ];
    List<string> orderedTags = [
      .. FeaturedTags.Where(t => tagCounts.ContainsKey(t.Id)).Select(t => t.Id),
      .. tagCounts
          .Where(t => !s_featuredByAlias.ContainsKey(t.Key))
          .OrderByDescending(t => t.Value)
          .ThenBy(t => t.Key, StringComparer.Ordinal)
          .Select(t => t.Key),
    ];
    List<LicenseFacet> orderedLicenses = [
      .. s_licenseFamilyOrder
          .Where(licensesByFamily.ContainsKey)
          .Select(f => new LicenseFacet(f, [.. licensesByFamily[f].Order(StringComparer.Ordinal)])),
    ];
    List<string> orderedDeps = [
      .. depCounts
          .OrderByDescending(d => d.Value)
          .ThenBy(d => d.Key, StringComparer.Ordinal)
          .Select(d => d.Key),
    ];
    List<string> orderedAuthors = [
      .. authorCounts
          .OrderByDescending(a => a.Value)
          .ThenBy(a => a.Key, StringComparer.Ordinal)
          .Select(a => a.Key),
    ];
    return new Facets(
        orderedCategories, orderedGames, orderedTags, orderedLicenses, orderedDeps, orderedAuthors);
  }

  /// The categories of package ("mod", "modpack", "addon", "world", "library").
  public static IReadOnlyList<string> Categories(Package package) {
    ArgumentNullException.ThrowIfNull(package);
    return package.Kinds.Count > 0 ? package.Kinds : ["mod"];
  }

  /// The license family of an SPDX license string.
  public static string LicenseFamily(string license) {
    if (string.IsNullOrWhiteSpace(license)) {
      return "none";
    }

    string id = license.Trim().ToUpperInvariant();
    if (id is "MIT" or "APACHE-2.0" or "ISC" or "ZLIB" or "CC0-1.0" or "UNLICENSE" or "0BSD"
        || id.StartsWith("BSD-", StringComparison.Ordinal)) {
      return "permissive";
    }

    if (id is "MPL-2.0" or "EPL-2.0" || id.StartsWith("LGPL-", StringComparison.Ordinal)) {
      return "weak-copyleft";
    }

    return id.StartsWith("GPL-", StringComparison.Ordinal)
        || id.StartsWith("AGPL-", StringComparison.Ordinal)
        ? "copyleft"
        : "other";
  }

  /// The offered variants of version for side and platform (protocol/lip-catalog.7.scd, "Offered
  /// variants").
  public static IReadOnlyList<string> OfferedVariants(
      DetailVersion version,
      string side,
      string platform) {
    ArgumentNullException.ThrowIfNull(version);
    ArgumentNullException.ThrowIfNull(side);
    ArgumentNullException.ThrowIfNull(platform);
    return ToInternal(version).OfferedVariants(side, platform);
  }

  /// The variant a launcher asks the engine for when installing variant of version of detail
  /// (protocol/lip-catalog.7.scd, "Legacy client variants").
  public static string InstallVariant(Detail detail, string version, string variant) {
    ArgumentNullException.ThrowIfNull(detail);
    ArgumentNullException.ThrowIfNull(version);
    ArgumentNullException.ThrowIfNull(variant);
    return LegacyVariants.InstallVariant(ToInternal(detail), version, variant).Variant;
  }

  /// The base variant of a legacy client variant ("client" -> "", "client_&lt;y&gt;" ->
  /// "&lt;y&gt;"); null for any other name (protocol/lip-catalog.7.scd, "Legacy client variants").
  public static string? LegacyClientBase(string variant) {
    ArgumentNullException.ThrowIfNull(variant);
    return LegacyVariants.Base(variant);
  }

  /// Whether variant of version fits a server workspace with game and loader
  /// (protocol/lip-catalog.7.scd, "Compatibility of the server").
  public static bool Fits(
      DetailVersion version,
      string variant,
      GameVersion? game,
      string? loader) {
    ArgumentNullException.ThrowIfNull(version);
    ArgumentNullException.ThrowIfNull(variant);
    string? gameVersion = game is null ? null : game.Patch ?? game.Release;
    return CatalogCompatibility.IsCompatible(
        ToInternal(version), variant, new CatalogWorkspace(gameVersion, loader));
  }

  /// Whether variant of version runs on client game with loaders (protocol/lip-catalog.7.scd,
  /// "Compatibility of the client").
  public static bool RunsOn(
      DetailVersion version,
      string variant,
      GameVersion game,
      LoaderList? loaders) {
    ArgumentNullException.ThrowIfNull(version);
    ArgumentNullException.ThrowIfNull(variant);
    ArgumentNullException.ThrowIfNull(game);
    CatalogVersion internalVersion = ToInternal(version);
    List<CatalogBuild> entries = [
      .. internalVersion.Builds.Where(b => b.Variant == variant && b.Side == "client"),
    ];
    if (entries.Count == 0) {
      return false;
    }

    LoaderDb db = loaders?.Inner ?? new LoaderDb();
    List<string> loaderRanges = [];
    List<string> gameRanges = [];
    foreach (CatalogBuild entry in entries) {
      foreach ((string rawKey, string rawRange) in entry.Dependencies) {
        string key = rawKey.Trim();
        string range = rawRange.Trim();
        if (key.Length == 0 || range.Length == 0) {
          continue;
        }

        if (CliDepKinds.IsGameKey(key)) {
          if (!gameRanges.Contains(range)) {
            gameRanges.Add(range);
          }
        } else if (CatalogVariants.IsLeviLamina(key)) {
          if (!loaderRanges.Contains(range)) {
            loaderRanges.Add(range);
          }
        }
      }
    }

    IReadOnlyList<string> clientGames = version.Games?.Client ?? [];
    if (clientGames.Count > 0) {
      return GameVersions.GamesInclude(clientGames, game.Build)
          && (loaderRanges.Count == 0 || db.IsEmpty
              || VersionOrder.CompatibleWithAny(loaderRanges, db.Versions(game.Build)));
    }

    if (gameRanges.Count > 0 && !GameVersions.SatisfiesAny(game.Build, gameRanges)) {
      return false;
    }

    return loaderRanges.Count == 0
        || (!db.IsEmpty && VersionOrder.CompatibleWithAny(loaderRanges, db.Versions(game.Build)));
  }

  /// Decides what installing a variant from the catalogue does (protocol/lip-catalog.7.scd,
  /// "Installing from the catalogue").
  public static InstallPlan Decide(PlanInput input) {
    ArgumentNullException.ThrowIfNull(input);
    CatalogVariant internalVariant = new(
        input.Variant.Key,
        input.Variant.PackageArgument,
        [
          .. input.Variant.Versions.Select(v => {
            Dictionary<string, string> others = new(StringComparer.Ordinal);
            foreach ((string k, string r) in v.Deps) {
              if (!CliDepKinds.IsGameKey(k) && !CatalogVariants.IsLeviLamina(k)) {
                others[k] = r;
              }
            }

            return new CatalogFile(
                v.Version,
                v.Prerelease,
                v.Deps,
                v.LoaderRanges,
                v.GameRanges,
                others,
                v.Games ?? [],
                v.Modpack);
          }),
        ]);
    InternalInstallState internalLoader = new(
        input.Loader.Installed,
        input.Loader.Explicit,
        input.Loader.Version ?? "",
        input.Loader.Error ?? "");
    InternalInstallState internalPackage = new(
        input.Package.Installed,
        input.Package.Explicit,
        input.Package.Version ?? "",
        input.Package.Error ?? "");
    InternalInstallPlan plan = InstallPlanner.Decide(new InstallPlanInput(
        internalVariant,
        input.Version ?? "",
        input.Game?.Build ?? "",
        input.Loaders?.Inner,
        internalLoader,
        internalPackage,
        input.LoaderVersion ?? ""));
    string action = plan.Action switch {
      InstallPlanner.ActionPromote => "mark",
      "" => "install",
      _ => plan.Action,
    };
    return new InstallPlan(
        string.IsNullOrEmpty(plan.Version) ? null : plan.Version,
        plan.NeedsLoader,
        plan.LoaderOptions,
        string.IsNullOrEmpty(plan.LoaderVersion) ? null : plan.LoaderVersion,
        plan.LoaderDowngrade,
        action,
        plan.Blocker);
  }

  /// Picks the game and optional loader for setting up an instance or server
  /// (protocol/lip-catalog.7.scd, "Setting up an instance"; protocol/lip-setup.1.scd, "The game
  /// version"); null when none exists.
  public static SetupTarget? SetupTarget(
      IReadOnlyList<string> loaderRanges,
      IReadOnlyList<string> gameRanges,
      LoaderList? loaders,
      IReadOnlyList<GameVersion> games) {
    ArgumentNullException.ThrowIfNull(loaderRanges);
    ArgumentNullException.ThrowIfNull(gameRanges);
    ArgumentNullException.ThrowIfNull(games);
    List<GameVersion> nonPreviews = [.. games.Where(g => !g.Preview)];
    List<string> availableBuilds = [.. nonPreviews.Select(g => g.Build)];
    InternalSetupTarget? chosen = InstallPlanner.SetupTargetOf(
        loaderRanges,
        gameRanges,
        loaders?.Inner,
        availableBuilds,
        availableBuilds.Count > 0
            ? g => availableBuilds.Any(b => GameVersions.GamesEqual(b, g.Trim()))
            : null);
    if (chosen is null) {
      return null;
    }

    GameVersion? matched = nonPreviews.FirstOrDefault(
        g => GameVersions.GamesEqual(g.Build, chosen.Game))
        ?? Versions.ParseGame(chosen.Game);
    return matched is null ? null : new SetupTarget(matched, chosen.Loader);
  }

  internal static CatalogVersion ToInternal(DetailVersion version) {
    List<CatalogBuild> builds = [];
    foreach ((string variantName, IReadOnlyList<Entry> entries) in version.Variants) {
      foreach (Entry entry in entries) {
        Dictionary<string, string> expandedDeps = new(StringComparer.Ordinal);
        foreach ((string k, string r) in entry.Deps) {
          if (!CliDepKinds.IsFake(k)) {
            expandedDeps.TryAdd(CliDepKinds.ExpandShorthand(k), r);
          }
        }

        builds.Add(new CatalogBuild(variantName, entry.Side, entry.Platform, expandedDeps) {
          Modpack = entry.Deps.ContainsKey(CliDepKinds.Modpack),
        });
      }
    }

    return new CatalogVersion(
        version.Version,
        CatalogVersion.IsPrerelease(version.Version),
        ParseTime(version.Released),
        builds,
        version.Format) {
      ListsVariants = version.Variants.Count > 0,
      ServerGames = version.Games?.Server,
      ClientGames = version.Games?.Client,
      ClientBuilds = version.ClientBuilds,
      VariantNames = [.. version.Variants.Keys],
    };
  }

  internal static CatalogDetail ToInternal(Detail detail) =>
      new(
          detail.Id,
          detail.License,
          detail.Repository,
          detail.Latest?.Version,
          detail.Latest?.Variant,
          [.. detail.Versions.Select(ToInternal)],
          [.. detail.Readmes.Select(r => new CatalogReadme(r.Lang, r.Text))]);

  internal static IReadOnlyList<string> DisplayTags(IReadOnlyList<string> rawTags) {
    List<string> tags = [];
    foreach (string raw in rawTags) {
      string tag = raw.Trim().ToLowerInvariant();
      if (tag.Length == 0 || s_hiddenTags.Contains(tag)
          || (!s_featuredByAlias.ContainsKey(tag)
              && (tag.StartsWith("platform:", StringComparison.Ordinal)
                  || tag.StartsWith("type:", StringComparison.Ordinal)))) {
        continue;
      }

      string shown = s_featuredByAlias.TryGetValue(tag, out FeaturedTag? group) ? group.Id : tag;
      if (!tags.Contains(shown)) {
        tags.Add(shown);
      }
    }

    return tags;
  }

  private static bool MatchesQuery(Package pkg, Query query) {
    if (query.Category.Count > 0 && !Categories(pkg).Any(query.Category.Contains)) {
      return false;
    }

    if (query.GameVersions.Count > 0) {
      List<string> pkgGames = [
        .. (pkg.Games?.Server ?? []),
        .. (pkg.Games?.Client ?? []),
      ];
      if (!pkgGames.Any(query.GameVersions.Contains)) {
        return false;
      }
    }

    if (query.License.Count > 0) {
      string family = string.IsNullOrEmpty(pkg.LicenseFamily)
          ? LicenseFamily(pkg.License ?? "")
          : pkg.LicenseFamily;
      if (!query.License.Contains(family)
          && (pkg.License is null || !query.License.Contains(pkg.License))) {
        return false;
      }
    }

    if (query.Deps.Count > 0) {
      HashSet<string> pkgDeps = [.. pkg.Deps.Keys.Select(CatalogQuery.DependencyKey)];
      if (!query.Deps.All(d => pkgDeps.Contains(CatalogQuery.DependencyKey(d)))) {
        return false;
      }
    }

    if (query.Authors.Count > 0
        && !query.Authors.Any(a => a.Equals(pkg.Owner, StringComparison.OrdinalIgnoreCase))) {
      return false;
    }

    if (query.Tags.Include.Count > 0 || query.Tags.Exclude.Count > 0) {
      IReadOnlyList<string> tags = DisplayTags(pkg.Tags);
      if (!query.Tags.Include.All(tags.Contains) || query.Tags.Exclude.Any(tags.Contains)) {
        return false;
      }
    }

    return true;
  }

  private static IReadOnlyDictionary<Package, int>? ScorePackages(
      IReadOnlyList<Package> packages, string text) {
    string query = (text ?? "").Trim().ToLowerInvariant();
    if (query.Length == 0) {
      return null;
    }

    string[] words = [
      .. query.Split([',', '，', '、'])
          .SelectMany(part => part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
          .Distinct(StringComparer.Ordinal),
    ];
    Dictionary<Package, int> scores = new(ReferenceEqualityComparer.Instance);
    foreach (Package pkg in packages) {
      string path = string.Join(' ', pkg.Identifier.Split('/').Skip(1));
      IEnumerable<string> labels = DisplayTags(pkg.Tags)
          .Where(s_featuredByAlias.ContainsKey)
          .SelectMany(t => s_featuredByAlias[t].Labels.Values);
      IEnumerable<string> tags = pkg.Tags
          .Select(t => t.Trim().ToLowerInvariant())
          .Where(t => t.Length > 0 && !s_hiddenTags.Contains(t)
              && !t.StartsWith("platform:", StringComparison.Ordinal)
              && !t.StartsWith("type:", StringComparison.Ordinal));
      (string Text, int Weight)[] fields = [
        (pkg.Name.ToLowerInvariant(), 3),
        ($"{path} {pkg.Owner}".ToLowerInvariant(), 2),
        (string.Join(' ', labels.Concat(tags).Distinct(StringComparer.Ordinal)).ToLowerInvariant(), 2),
        (pkg.Description.ToLowerInvariant(), 1),
      ];

      int total = 0;
      bool all = true;
      foreach (string word in words) {
        int score = fields.Sum(field => field.Weight * MatchQuality(field.Text, word));
        if (score == 0) {
          all = false;
          break;
        }

        total += score;
      }

      if (all) {
        scores[pkg] = total + (fields[0].Text == query ? 100 : 0);
      }
    }

    return scores;
  }

  private static int MatchQuality(string text, string word) {
    int best = 0;
    for (int at = text.IndexOf(word, StringComparison.Ordinal); at >= 0;
        at = text.IndexOf(word, at + 1, StringComparison.Ordinal)) {
      bool start = at == 0 || !IsWordChar(text[at - 1]);
      bool end = at + word.Length >= text.Length || !IsWordChar(text[at + word.Length]);
      best = Math.Max(best, start ? (end ? 3 : 2) : 1);
      if (best == 3) {
        break;
      }
    }

    return best;
  }

  private static bool IsWordChar(char c) => char.GetUnicodeCategory(c) switch {
    UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter
        or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter
        or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber
        or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber => true,
    _ => false,
  };

  private static DateTimeOffset? ParseTime(string? value) =>
      DateTimeOffset.TryParse(
          value, CultureInfo.InvariantCulture,
          DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
          out DateTimeOffset time)
          ? time
          : null;

  private static string VersionSortKey(string version) =>
      string.Join('.', version.Split('.').Select(part => part.PadLeft(6, '0')));
}

/// Options for opening a CatalogClient (protocol/lip-sdk.3.scd, "catalog"). BaseUrl defaults to
/// https://levimc.org/api/v5/mods/; MaxAge is in seconds (600 by default).
public sealed record CatalogOptions(
    string Side,
    string Platform,
    Uri? BaseUrl = null,
    int MaxAge = 600);

/// A client of the levimc.org catalogue (protocol/lip-sdk.3.scd, "catalog"; protocol/lip-catalog.7.scd).
public sealed class CatalogClient {
  private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20);
  private readonly HostServices _host;
  private readonly CliCache _cache;
  private readonly Lock _gate = new();
  private (CatalogIndex Index, DateTimeOffset ReadAt)? _cachedIndex;

  internal CatalogClient(
      Uri baseUrl, string side, string platform, int maxAge, HostServices host) {
    BaseUrl = baseUrl;
    Side = side;
    Platform = platform;
    MaxAge = maxAge;
    _host = host;
    _cache = new CliCache(CliFileSystem.For(host.Environment), host.Environment.CacheDir);
  }

  public Uri BaseUrl { get; }

  public string Side { get; }

  public string Platform { get; }

  public int MaxAge { get; }

  /// Reads index.json and the files of its mods; stale is true when served from cache on failure.
  public async Task<CatalogIndex> LoadAsync(
      bool refresh, CancellationToken cancellationToken = default) {
    if (!refresh) {
      lock (_gate) {
        if (_cachedIndex is { } kept
            && DateTimeOffset.UtcNow - kept.ReadAt < TimeSpan.FromSeconds(MaxAge)) {
          return kept.Index;
        }
      }
    }

    string url = BaseUrl.AbsoluteUri + "index.json";
    (string text, DateTimeOffset fetched, bool stale) =
        await ReadCachedTextAsync(url, refresh, modFile: false, cancellationToken);
    CatalogIndex index = ParseIndex(text, fetched, stale);
    lock (_gate) {
      _cachedIndex = (index, DateTimeOffset.UtcNow);
    }

    return index;
  }

  /// Reads the file of the mod id; throws LipException (ERR_PKG_NOT_FOUND) when missing.
  public async Task<Detail> DetailAsync(string id, CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(id);
    string cleanId = id.Split('#', '@')[0].Trim('/');
    string url = $"{BaseUrl.AbsoluteUri}{cleanId}/index.json";
    (string text, _, _) = await ReadCachedTextAsync(
        url, forceRefresh: false, modFile: true, cancellationToken);
    return ParseDetail(cleanId, text);
  }

  /// Reads popularity statistics for all mods in index.json (protocol/lip-catalog.7.scd,
  /// "Popularity").
  public async Task<IReadOnlyDictionary<string, Stats>> StatsAsync(
      CancellationToken cancellationToken = default) {
    CatalogIndex index = await LoadAsync(refresh: false, cancellationToken);
    Dictionary<string, Stats> result = new(StringComparer.OrdinalIgnoreCase);
    foreach (Package pkg in index.Packages) {
      result[pkg.Identifier] = new Stats(pkg.Stars, pkg.Downloads, pkg.Percentile, pkg.Heat);
    }

    return result;
  }

  /// Lists the versions from the catalogue file of id for a user interface (protocol/lip-sdk.3.scd,
  /// "Version lists").
  public async Task<IReadOnlyList<string>> VersionListAsync(
      string id,
      CancellationToken cancellationToken = default) {
    Detail detail = await DetailAsync(id, cancellationToken);
    return [.. detail.Versions.Select(v => v.Version)];
  }

  /// Lists the builds of the game for side and platform (protocol/lip-sdk.3.scd, "Game versions").
  public async Task<IReadOnlyList<GameVersion>> GameVersionsAsync(
      string side,
      string platform,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(side);
    ArgumentNullException.ThrowIfNull(platform);
    if (GameVersionLists.UrlOf(side, platform) is not { } url) {
      return [];
    }

    (string text, _, _) = await ReadCachedTextAsync(
        url, forceRefresh: false, modFile: false, cancellationToken);
    IReadOnlyList<GameVersionEntry> entries = GameVersionLists.Parse(side, platform, text);
    List<GameVersion> result = [];
    string hint = side.Equals("server", StringComparison.OrdinalIgnoreCase)
        ? (platform.Equals("linux-x64", StringComparison.OrdinalIgnoreCase) ? "linux" : "windows")
        : "";
    foreach (GameVersionEntry entry in entries) {
      if (GameVersions.ParseGame(entry.Version) is { } names) {
        result.Add(new GameVersion(entry.Version, names.Release, names.Patch, hint, entry.Preview));
      }
    }

    return result;
  }

  /// Reads the client loader list from the file of LeviLamina (protocol/lip-catalog.7.scd,
  /// "Compatibility of the client").
  public async Task<LoaderList> LoaderListAsync(CancellationToken cancellationToken = default) {
    try {
      Detail detail = await DetailAsync(CatalogVariants.LeviLamina, cancellationToken);
      return new LoaderList(LoaderDb.Of(Catalog.ToInternal(detail)));
    }
    catch (LipException ex) when (ex.Code != ErrorCodes.PkgTaskCancelled) {
      throw new LipException(
          ErrorCodes.FetchLoaderDb,
          $"Could not read the loader list: {ex.Message}",
          ex);
    }
  }

  private sealed record CacheMeta(
      DateTimeOffset Fetched, string Sha256, string? ETag, string? LastModified);

  private async Task<(string Body, DateTimeOffset Fetched, bool Stale)> ReadCachedTextAsync(
      string url, bool forceRefresh, bool modFile, CancellationToken cancellationToken) {
    DateTimeOffset now = DateTimeOffset.UtcNow;
    (string? cached, CacheMeta? meta) = await ReadFromCacheAsync(url);
    if (!forceRefresh && cached is not null && meta is not null
        && now - meta.Fetched < TimeSpan.FromSeconds(MaxAge) && meta.Fetched <= now) {
      return (cached, meta.Fetched, false);
    }

    try {
      IFlurlRequest request = CliHttp.Request(url, _host.Environment)
          .WithTimeout(s_timeout)
          .AllowHttpStatus(304, 404);
      if (cached is not null && meta?.ETag is not null) {
        request = request.WithHeader("If-None-Match", meta.ETag);
      }

      if (cached is not null && meta?.LastModified is not null) {
        request = request.WithHeader("If-Modified-Since", meta.LastModified);
      }

      using IFlurlResponse response = await request.GetAsync(cancellationToken: cancellationToken);
      string? Header(string name) =>
          response.Headers.TryGetFirst(name, out string? value) ? value : null;

      if (response.StatusCode == 304 && cached is not null) {
        await WriteToCacheAsync(url, null, meta! with { Fetched = now });
        return (cached, now, false);
      }

      if (response.StatusCode == 404 && modFile) {
        throw new LipException(ErrorCodes.PkgNotFound, $"The catalogue has no file at {url}.");
      }

      if (response.StatusCode is >= 200 and < 300) {
        string body = await response.GetStringAsync();
        byte[] bytes = Encoding.UTF8.GetBytes(body);
        await WriteToCacheAsync(url, bytes, new CacheMeta(
            now, Convert.ToHexStringLower(SHA256.HashData(bytes)),
            Header("ETag"), Header("Last-Modified")));
        return (body, now, false);
      }

      if (cached is not null) {
        return (cached, meta?.Fetched ?? now, true);
      }

      throw new LipException(
          CliErrorCodes.PkgIndexUnavailable,
          $"Could not read the mod catalogue at {url}: HTTP {response.StatusCode}.");
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Catalogue request was cancelled.", ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      if (cached is not null) {
        return (cached, meta?.Fetched ?? now, true);
      }

      bool timeout = ex is FlurlHttpTimeoutException or TimeoutException
          || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested);
      throw new LipException(
          timeout ? CliErrorCodes.PkgIndexTimeout : CliErrorCodes.PkgIndexUnavailable,
          $"Could not read the mod catalogue at {url}: {ex.Message}",
          ex);
    }
  }

  private async Task<(string? Body, CacheMeta? Meta)> ReadFromCacheAsync(string url) {
    try {
      if (await _cache.TryGetFileAsync(CliCache.HttpKey(url)) is not { } file) {
        return (null, null);
      }

      byte[] body = await file.FileSystem.File.ReadAllBytesAsync(file.FullName);
      string text = Encoding.UTF8.GetString(body);
      if (await _cache.TryGetFileAsync(CliCache.HttpMetaKey(url)) is not { } metaFile) {
        return (text, null);
      }

      using JsonDocument document = JsonDocument.Parse(
          await metaFile.FileSystem.File.ReadAllBytesAsync(metaFile.FullName));
      JsonElement root = document.RootElement;
      string? sha = JsonStr(root, "sha256");
      CacheMeta? meta = sha == Convert.ToHexStringLower(SHA256.HashData(body))
          && DateTimeOffset.TryParse(
              JsonStr(root, "fetched"), CultureInfo.InvariantCulture,
              DateTimeStyles.AssumeUniversal, out DateTimeOffset fetched)
          ? new CacheMeta(fetched, sha, JsonStr(root, "etag"), JsonStr(root, "last_modified"))
          : null;
      return (text, meta);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
        or DecoderFallbackException) {
      return (null, null);
    }
  }

  private async Task WriteToCacheAsync(string url, byte[]? body, CacheMeta meta) {
    try {
      if (body is not null) {
        await _cache.PutFileAsync(CliCache.HttpKey(url), body);
      }

      JsonObject json = new() {
        ["fetched"] = meta.Fetched.ToUniversalTime().ToString(
            "yyyy-MM-dd'T'HH:mm:ss.fffK", CultureInfo.InvariantCulture),
        ["sha256"] = meta.Sha256,
      };
      if (meta.ETag is not null) {
        json["etag"] = meta.ETag;
      }

      if (meta.LastModified is not null) {
        json["last_modified"] = meta.LastModified;
      }

      await _cache.PutFileAsync(
          CliCache.HttpMetaKey(url), Encoding.UTF8.GetBytes(json.ToJsonString()));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      // Cache write failure does not fail the read.
    }
  }

  private static CatalogIndex ParseIndex(string json, DateTimeOffset fetched, bool stale) {
    JsonDocument document;
    try {
      document = JsonDocument.Parse(json);
    }
    catch (JsonException ex) {
      throw new LipException(
          CliErrorCodes.PkgIndexUnavailable, $"Invalid catalogue index JSON: {ex.Message}", ex);
    }

    using (document) {
      List<Package> raw = [];
      HashSet<string> seen = new(StringComparer.Ordinal);
      if (document.RootElement.ValueKind == JsonValueKind.Object
          && document.RootElement.TryGetProperty("mods", out JsonElement list)
          && list.ValueKind == JsonValueKind.Array) {
        foreach (JsonElement mod in list.EnumerateArray()) {
          string id = JsonStr(mod, "id") ?? "";
          if (id.Length == 0 || !seen.Add(CliPackageNames.Fold(id))) {
            continue;
          }

          Games? games = ParseGames(mod);
          List<string> kinds = ParseKinds(id, JsonStrings(mod, "kinds"));
          string? license = JsonStr(mod, "license");
          string effectiveLicense = ResolveLicenseOverride(id, license) ?? "";
          raw.Add(new Package(
              id,
              JsonStr(mod, "name") ?? id[(id.LastIndexOf('/') + 1)..],
              JsonStr(mod, "description") ?? "",
              JsonStr(mod, "owner") ?? "",
              JsonStr(mod, "url") ?? "",
              license,
              Catalog.LicenseFamily(effectiveLicense),
              JsonStrings(mod, "tags"),
              JsonStrings(mod, "side"),
              JsonStrings(mod, "platform"),
              ParseDeps(mod),
              JsonCount(mod, "stars") ?? 0,
              JsonCount(mod, "downloads"),
              0,
              0,
              JsonStr(mod, "updated") ?? "",
              JsonStr(mod, "created") ?? "",
              JsonLong(mod, "requiredBy"),
              kinds,
              kinds.Contains("modpack"),
              games,
              [],
              [],
              "",
              []));
        }
      }

      IReadOnlyList<CatalogPopularity.Rank> ranks = CatalogPopularity.Ranks(
          [.. raw.Select(m => (m.Stars, m.Downloads))]);
      List<Package> ranked = [
        .. raw.Select((m, i) => m with {
          Percentile = ranks[i].Percentile,
          Heat = ranks[i].Heat,
        }),
      ];
      return new CatalogIndex(ranked, fetched, stale);
    }
  }

  private static Detail ParseDetail(string id, string json) {
    JsonDocument document;
    try {
      document = JsonDocument.Parse(json);
    }
    catch (JsonException ex) {
      throw new LipException(
          CliErrorCodes.PkgIndexUnavailable, $"Invalid catalogue detail JSON for {id}: {ex.Message}", ex);
    }

    using (document) {
      JsonElement root = document.RootElement;
      if (root.ValueKind != JsonValueKind.Object) {
        throw new LipException(
            CliErrorCodes.PkgIndexUnavailable, $"The catalogue file of {id} is not a JSON object.");
      }

      DetailLatest? latest = null;
      if (root.TryGetProperty("latest", out JsonElement l) && l.ValueKind == JsonValueKind.Object
          && JsonStr(l, "version") is { Length: > 0 } lv) {
        latest = new DetailLatest(lv, JsonStr(l, "variant") ?? "");
      }

      Dictionary<string, DetailDependency> dependencies = new(StringComparer.Ordinal);
      if (root.TryGetProperty("dependencies", out JsonElement depsObj)
          && depsObj.ValueKind == JsonValueKind.Object) {
        foreach (JsonProperty p in depsObj.EnumerateObject()) {
          if (p.Value.ValueKind == JsonValueKind.Object) {
            dependencies[p.Name] = new DetailDependency(
                JsonStr(p.Value, "id") ?? p.Name,
                JsonStr(p.Value, "name") ?? "",
                JsonStr(p.Value, "owner") ?? "",
                JsonStr(p.Value, "url") ?? "");
          }
        }
      }

      List<DetailVersion> versions = [];
      if (root.TryGetProperty("versions", out JsonElement list)
          && list.ValueKind == JsonValueKind.Array) {
        foreach (JsonElement version in list.EnumerateArray()) {
          if (JsonStr(version, "version") is not { Length: > 0 } name) {
            continue;
          }

          int? format = version.TryGetProperty("format", out JsonElement f)
              && f.ValueKind == JsonValueKind.Number && f.TryGetInt32(out int n)
              ? n
              : null;
          Dictionary<string, IReadOnlyList<Entry>> variants = new(StringComparer.Ordinal);
          if (version.TryGetProperty("variants", out JsonElement vObj)
              && vObj.ValueKind == JsonValueKind.Object) {
            foreach (JsonProperty vProp in vObj.EnumerateObject()) {
              List<Entry> entries = [];
              if (vProp.Value.ValueKind == JsonValueKind.Array) {
                foreach (JsonElement e in vProp.Value.EnumerateArray()) {
                  if (e.ValueKind == JsonValueKind.Object) {
                    entries.Add(new Entry(
                        JsonStr(e, "side") ?? "",
                        JsonStr(e, "platform") ?? "",
                        JsonStringMap(e, "deps")));
                  }
                }
              }

              variants[vProp.Name] = entries;
            }
          }

          List<string> clientBuilds = version.TryGetProperty("builds", out JsonElement builds)
              && builds.ValueKind == JsonValueKind.Object
              && builds.TryGetProperty("client", out JsonElement cb)
              && cb.ValueKind == JsonValueKind.Array
              ? [.. cb.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!)]
              : [];

          versions.Add(new DetailVersion(
              name,
              format,
              JsonStr(version, "released") ?? "",
              variants,
              ParseGames(version),
              clientBuilds));
        }
      }

      List<Readme> readmes = [];
      if (root.TryGetProperty("readmes", out JsonElement rList)
          && rList.ValueKind == JsonValueKind.Array) {
        foreach (JsonElement r in rList.EnumerateArray()) {
          if (r.ValueKind == JsonValueKind.Object && JsonStr(r, "text") is { Length: > 0 } text) {
            readmes.Add(new Readme(JsonStr(r, "lang") ?? "", text));
          }
        }
      }

      string modId = JsonStr(root, "id") ?? id;
      return new Detail(
          modId,
          JsonStr(root, "name") ?? modId[(modId.LastIndexOf('/') + 1)..],
          JsonStr(root, "description") ?? "",
          JsonStr(root, "owner") ?? "",
          JsonStr(root, "url") ?? "",
          JsonStr(root, "repository") ?? "",
          JsonStr(root, "license"),
          JsonStrings(root, "tags"),
          JsonStrings(root, "side"),
          JsonStrings(root, "platform"),
          ParseDeps(root),
          JsonCount(root, "stars") ?? 0,
          JsonCount(root, "downloads"),
          JsonStr(root, "updated") ?? "",
          JsonStr(root, "created") ?? "",
          JsonLong(root, "requiredBy"),
          ParseKinds(modId, JsonStrings(root, "kinds")),
          ParseGames(root),
          latest,
          dependencies,
          versions,
          readmes);
    }
  }

  private static string? ResolveLicenseOverride(string id, string? license) {
    string[] parts = id.ToLowerInvariant().Split('/');
    if (parts.Length >= 2) {
      string slug = $"{parts[^2]}/{parts[^1]}";
      if (slug == "copper-lamp/bschat") {
        return "AGPL-3.0";
      }

      if (slug == "ieckseyr/hologramlib") {
        return "MIT";
      }
    }

    return string.IsNullOrEmpty(license) ? null : license;
  }

  private static Games? ParseGames(JsonElement element) {
    if (element.ValueKind != JsonValueKind.Object
        || !element.TryGetProperty("games", out JsonElement games)
        || games.ValueKind != JsonValueKind.Object) {
      return null;
    }

    List<string>? server = games.TryGetProperty("server", out JsonElement s)
        && s.ValueKind == JsonValueKind.Array
        ? [.. s.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!)]
        : null;
    List<string>? client = games.TryGetProperty("client", out JsonElement c)
        && c.ValueKind == JsonValueKind.Array
        ? [.. c.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!)]
        : null;
    return server is null && client is null ? null : new Games(server, client);
  }

  private static List<string> ParseKinds(string id, List<string> kinds) {
    bool library = kinds.Contains("library") || CliDepKinds.HasLibrary(id, []);
    List<string> known = [
      .. CatalogQuery.Categories.Select(c => c.Id)
          .Where(kind => kind == "library" ? library : kinds.Contains(kind)),
    ];
    if (known.Contains("modpack")) {
      return ["modpack"];
    }

    return known.Any(kind => kind != "library") ? known : ["mod", .. known];
  }

  private static Dictionary<string, string> ParseDeps(JsonElement element) {
    Dictionary<string, string> deps = new(StringComparer.Ordinal);
    foreach ((string key, string range) in JsonStringMap(element, "deps")) {
      if (!CliDepKinds.IsFake(key)) {
        deps.TryAdd(CliDepKinds.ExpandShorthand(key), range);
      }
    }

    return deps;
  }

  private static string? JsonStr(JsonElement element, string name) =>
      element.ValueKind == JsonValueKind.Object
      && element.TryGetProperty(name, out JsonElement value)
      && value.ValueKind == JsonValueKind.String
          ? value.GetString()
          : null;

  private static long JsonLong(JsonElement element, string name) =>
      element.ValueKind == JsonValueKind.Object
      && element.TryGetProperty(name, out JsonElement value)
      && value.ValueKind == JsonValueKind.Number
      && value.TryGetDouble(out double number)
          ? (long)number
          : 0;

  private static long? JsonCount(JsonElement element, string name) =>
      element.ValueKind == JsonValueKind.Object
      && element.TryGetProperty(name, out JsonElement value)
          ? CatalogCount.Of(value)
          : null;

  private static List<string> JsonStrings(JsonElement element, string name) {
    List<string> values = [];
    if (element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out JsonElement list)
        && list.ValueKind == JsonValueKind.Array) {
      foreach (JsonElement value in list.EnumerateArray()) {
        if (value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } s) {
          values.Add(s);
        }
      }
    }

    return values;
  }

  private static Dictionary<string, string> JsonStringMap(JsonElement element, string name) {
    Dictionary<string, string> values = new(StringComparer.Ordinal);
    if (element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out JsonElement map)
        && map.ValueKind == JsonValueKind.Object) {
      foreach (JsonProperty prop in map.EnumerateObject()) {
        if (prop.Value.ValueKind == JsonValueKind.String) {
          values[prop.Name] = prop.Value.GetString() ?? "";
        }
      }
    }

    return values;
  }
}

/// A loaded catalogue index (protocol/lip-sdk.3.scd, "catalog").
public sealed record CatalogIndex(
    IReadOnlyList<Package> Packages,
    DateTimeOffset Fetched,
    bool Stale);

/// Popularity statistics of a mod (protocol/lip-catalog.7.scd, "Popularity").
public sealed record Stats(long Stars, long? Downloads, double Percentile, long Heat);

/// The client loader list mapping client game builds to LeviLamina versions
/// (protocol/lip-catalog.7.scd, "Compatibility of the client").
public sealed class LoaderList {
  internal LoaderList(LoaderDb inner) => Inner = inner;

  internal LoaderDb Inner { get; }

  /// The LeviLamina versions listed for game, in file order.
  public IReadOnlyList<string> Versions(string game) => Inner.Versions(game);

  /// The game builds in the loader list.
  public IReadOnlyList<string> Games() => Inner.GameVersions();
}

/// A mod of the catalogue as a client reads it (protocol/lip-catalog.7.scd, "Members").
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

/// The file of a mod (protocol/lip-catalog.7.scd, "Members").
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

/// The latest version and variant offered by a mod file (protocol/lip-catalog.7.scd, "Members").
public sealed record DetailLatest(string Version, string Variant);

/// A dependency entry in a mod file's dependencies map (protocol/lip-catalog.7.scd, "Members").
public sealed record DetailDependency(string Id, string Name, string Owner, string Url);

/// One version in a mod file (protocol/lip-catalog.7.scd, "Members").
public sealed record DetailVersion(
    string Version,
    int? Format,
    string Released,
    IReadOnlyDictionary<string, IReadOnlyList<Entry>> Variants,
    Games? Games,
    IReadOnlyList<string> ClientBuilds);

/// One entry of a variant in a mod file (protocol/lip-catalog.7.scd, "Members").
public sealed record Entry(string Side, string Platform, IReadOnlyDictionary<string, string> Deps);

/// Game versions per side derived by the catalogue (protocol/lip-catalog.7.scd, "Games").
public sealed record Games(IReadOnlyList<string>? Server, IReadOnlyList<string>? Client);

/// A localized README of a mod (protocol/lip-catalog.7.scd, "Members").
public sealed record Readme(string Lang, string Text);

/// An offered variant of a package with its versions (protocol/lip-catalog.7.scd, "Offered
/// variants").
public sealed record Variant(
    string Key,
    string PackageArgument,
    IReadOnlyList<VariantVersion> Versions);

/// One version of an offered variant with its resolved dependency ranges
/// (protocol/lip-catalog.7.scd, "Installing from the catalogue").
public sealed record VariantVersion(
    string Version,
    bool Prerelease,
    IReadOnlyDictionary<string, string> Deps,
    IReadOnlyList<string> LoaderRanges,
    IReadOnlyList<string> GameRanges,
    IReadOnlyList<string>? Games,
    bool Modpack);

/// Search, filter and sort criteria for Catalog.Search (protocol/lip-sdk.3.scd, "catalog").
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

/// Included and excluded values of a tag filter.
public sealed record Facet(IReadOnlyList<string> Include, IReadOnlyList<string> Exclude);

/// Available filter values across a list of packages (protocol/lip-sdk.3.scd, "catalog").
public sealed record Facets(
    IReadOnlyList<string> Category,
    IReadOnlyList<string> GameVersions,
    IReadOnlyList<string> Tags,
    IReadOnlyList<LicenseFacet> License,
    IReadOnlyList<string> Deps,
    IReadOnlyList<string> Authors);

/// A license family and its SPDX license identifiers.
public sealed record LicenseFacet(string Family, IReadOnlyList<string> Ids);

/// A featured tag with its aliases and localized labels ("en", "zh-Hans", "zh-Hant").
public sealed record FeaturedTag(
    string Id,
    IReadOnlyList<string> Aliases,
    IReadOnlyDictionary<string, string> Labels);

/// Input to Catalog.Decide (protocol/lip-catalog.7.scd, "Installing from the catalogue").
public sealed record PlanInput(
    Variant Variant,
    string? Version,
    GameVersion? Game,
    LoaderList? Loaders,
    InstallState Loader,
    InstallState Package,
    string? LoaderVersion);

/// The installed state of a package or loader in a workspace.
public sealed record InstallState(
    bool Installed,
    bool Explicit,
    string? Version,
    string? Error);

/// The install decision returned by Catalog.Decide (protocol/lip-catalog.7.scd, "Installing from
/// the catalogue"): Action is "install", "upgrade", "downgrade", "mark" or "reinstall", and
/// Blocker is an ErrorCodes constant or null.
public sealed record InstallPlan(
    string? Version,
    bool NeedsLoader,
    IReadOnlyList<string> LoaderChoices,
    string? LoaderVersion,
    bool LoaderDowngrade,
    string Action,
    string? Blocker);

/// The game and optional loader version chosen by Catalog.SetupTarget.
public sealed record SetupTarget(GameVersion Game, string? Loader);
