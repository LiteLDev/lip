using System.Globalization;
using Lip.Cli.Internal;

namespace Lip.Cli.Modules.Catalog;

/// A mod of the catalogue (protocol/lip-tui.1.scd, "Catalogue"), as index.json lists it. Id is a
/// package argument that names the mod. GameVersions are the versions of the game that the mod
/// is shown with and filtered by: the member server of its "games" for a mod of the catalogue,
/// the versions of the game of its files for a project of CurseForge. Stars are a non-negative
/// integer, 0 when index.json does not give one (protocol/lip-catalog.7.scd, "Members").
internal sealed record CatalogMod(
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
  /// How many times the mod was downloaded, a non-negative integer; null when index.json does
  /// not give one, which is not the same as never (protocol/lip-catalog.7.scd, "Members").
  public long? Downloads { get; init; }

  /// Where the mod ranks among every mod of the catalogue by how popular it is, from 0 (none
  /// is more popular) to below 1 (CatalogPopularity); 0 for a project of CurseForge.
  public double Percentile { get; init; }

  /// How popular the mod is, as Resources shows it (CatalogPopularity); 0 for a project
  /// of CurseForge.
  public long Heat { get; init; }

  /// Whether the latest version of the mod is a modpack: whether its Kinds have "modpack"
  /// (protocol/lip-catalog.7.scd, "Members"); false for a project of CurseForge.
  public bool Modpack => Kinds.Contains("modpack");

  /// What the latest version of the mod is, as index.json says with "kinds": "modpack" alone,
  /// else any of "mod", "addon" (behavior or resource packs) and "world", in the order of
  /// CatalogQuery.Categories, and "library" besides them when the latest version has
  /// "@library", as written or by the transitional rule (DependencyKinds.HasLibrary); without
  /// any but "library", "mod" too. Empty for a project of CurseForge.
  public IReadOnlyList<string> Kinds { get; init; } = [];

  /// The versions of the game, a.b.c, that the latest version of the mod runs on as a server,
  /// as the catalogue derives them along its dependencies; null when index.json does not say.
  public IReadOnlyList<string>? ServerGames { get; init; }

  /// Whether the latest version of the mod has an entry for the side.
  public bool RunsOn(string side) => Sides.Contains(side, StringComparer.OrdinalIgnoreCase);
}

/// One entry of a variant of a version of a mod: what the variant is built for, and the
/// packages that it depends on, by their ids, with the range of each. Variant is "" for the
/// default variant.
internal sealed record CatalogBuild(
    string Variant, string Side, string Platform, IReadOnlyDictionary<string, string> Dependencies) {
  /// Whether "deps" of the entry has the fake dependency "@modpack" (protocol/lip-package.7.scd,
  /// "Dependency kinds").
  public bool Modpack { get; init; }

  /// Whether the entry has the fake dependency "@library", as written or by the transitional
  /// rule (DependencyKinds.HasLibrary). A mark only.
  public bool Library { get; init; }
}

/// One version of a mod, as its file of the catalogue lists it, with the entries of all of its
/// variants; there is none when the file does not say which variants the version has. Format is
/// 4 for a version read from a lip.toml, null for one read from a tooth.json.
internal sealed record CatalogVersion(
    string Version, bool Prerelease, DateTimeOffset? Released, IReadOnlyList<CatalogBuild> Builds,
    int? Format = null) {
  private readonly bool _listsVariants;

  /// Whether the file says which variants the version has: it has variants, even with no
  /// entry ("variants": {}, or variants whose entries are []). A version with an entry lists
  /// them.
  public bool ListsVariants {
    get => _listsVariants || Builds.Count > 0;
    init => _listsVariants = value;
  }

  /// The versions of the game, a.b.c, that the version runs on as a server, as the catalogue
  /// derives them along its dependencies on the server source ("games": { "server": [...] });
  /// null when the file does not say, and CatalogCompatibility then reads the dependencies.
  public IReadOnlyList<string>? ServerGames { get; init; }

  /// The versions of the game, a.b.c, that the version runs on as a client ("games": {
  /// "client": [...] }); null when the file does not say.
  public IReadOnlyList<string>? ClientGames { get; init; }

  /// The builds of the client, as Mojang writes them, that the version runs on ("builds": {
  /// "client": [...] }); null when the file does not say. Those of LeviLamina make the loader
  /// list (LoaderDb).
  public IReadOnlyList<string>? ClientBuilds { get; init; }

  /// The names of the variants of the version in the order of the file, those without entries
  /// included; empty when the file lists no variants.
  public IReadOnlyList<string> VariantNames {
    get => _variantNames ?? [.. Builds.Select(build => build.Variant).Distinct(StringComparer.Ordinal)];
    init => _variantNames = value;
  }

  private readonly IReadOnlyList<string>? _variantNames;

  /// The variants that the version offers to lip (protocol/lip-catalog.7.scd, "Offered variants"):
  /// those that have an entry for a server, the default variant ("") first, but for a variant
  /// "client" or "client_" followed by y of a version read from a tooth.json, which is for the
  /// client only (protocol/lip-compatibility.7.scd, "tooth.json"); the default variant alone when
  /// the version has no variants. A version whose variants have no entry for a server offers
  /// none.
  public IReadOnlyList<string> Variants => OfferedVariants("server");

  /// The offered variants of the version for a side (protocol/lip-catalog.7.scd, "Offered
  /// variants"), with an entry for platform too when it is not "":
  /// - for the server, as lip offers them: the variants with an entry for a server, but a
  ///   legacy client variant of a version not of format 4: "", then the others in the order of
  ///   the file. A version without variants offers "" alone.
  /// - for the client, as a launcher offers them: the variants with an entry for a client,
  ///   "client" first, then "", then the others by name.
  public IReadOnlyList<string> OfferedVariants(string side, string platform = "") {
    bool Has(CatalogBuild build) =>
        build.Side == side
        && (platform.Length == 0 || build.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase));
    if (side != "server") {
      return [
        .. Builds.Where(Has).Select(build => build.Variant).Distinct(StringComparer.Ordinal)
            .OrderBy(LauncherRank).ThenBy(name => name, StringComparer.Ordinal),
      ];
    }

    return !ListsVariants
        ? [""]
        : [
          .. Builds.Where(build => Has(build)
                  && (Format == 4 || LegacyVariants.Base(build.Variant) is null))
              .Select(build => build.Variant)
              .Distinct(StringComparer.Ordinal).OrderBy(variant => variant.Length == 0 ? 0 : 1),
        ];
  }

  /// The order in which a launcher offers variants: "client", "", then the others.
  private static int LauncherRank(string name) => name switch {
    "client" => 0,
    "" => 1,
    _ => 2,
  };

  /// The entries of a variant for a server.
  public IEnumerable<CatalogBuild> ServerBuilds(string variant) =>
      Builds.Where(build => build.Side == "server" && build.Variant == variant);

  /// Whether a version is a prerelease: whether it has a "-", the rule every client of Resources
  /// (levimc.org, LeviLauncher, LeviLauncher-Android) follows, build metadata included.
  public static bool IsPrerelease(string version) => version.Contains('-');

  /// The latest of versions, listed newest first: the newest that is not a prerelease, or the
  /// newest when every one is; null for none.
  public static CatalogVersion? Latest(IReadOnlyList<CatalogVersion> versions) =>
      versions.FirstOrDefault(version => !version.Prerelease) ?? versions.FirstOrDefault();
}

/// A README of a mod: its text and its language (a BCP 47 tag such as "en", "zh-Hans" or
/// "zh-Hant"), or null when the language is not known.
internal sealed record CatalogReadme(string? Lang, string Text);

/// What the file of a mod adds to its entry in index.json.
internal sealed record CatalogDetail(
    string Id,
    string? License,
    string? Repository,
    string? LatestVersion,
    string? LatestVariant,
    IReadOnlyList<CatalogVersion> Versions,
    IReadOnlyList<CatalogReadme> Readmes) {
  /// The README to show in an interface whose language is language ("en", "zh-Hans" or
  /// "zh-Hant"), as levimc.org picks it: the one in that language; for Chinese, else the one in
  /// the other script, else any other Chinese one; else the first. Null when there is none.
  public string? Readme(string language) {
    string[] wanted = language switch {
      "zh-Hans" => ["zh-Hans", "zh-Hant"],
      "zh-Hant" => ["zh-Hant", "zh-Hans"],
      _ => [language],
    };
    foreach (string lang in wanted) {
      if (Readmes.FirstOrDefault(readme => SameLanguage(readme.Lang, lang)) is { } hit) {
        return hit.Text;
      }
    }

    if (language.StartsWith("zh", StringComparison.Ordinal)
        && Readmes.FirstOrDefault(readme => IsChinese(readme.Lang)) is { } chinese) {
      return chinese.Text;
    }

    return Readmes.FirstOrDefault()?.Text;
  }

  private static bool SameLanguage(string? a, string b) =>
      string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

  private static bool IsChinese(string? lang) =>
      lang is not null
      && (string.Equals(lang, "zh", StringComparison.OrdinalIgnoreCase)
        || lang.StartsWith("zh-", StringComparison.OrdinalIgnoreCase)
        || lang.StartsWith("zh_", StringComparison.OrdinalIgnoreCase));

  /// Every variant that a version of the mod has an entry for a server in, the default variant
  /// ("") first, the others as the file first names them; the default variant alone when the
  /// file lists no version.
  public IReadOnlyList<string> ServerVariants() {
    List<string> variants = [
      .. Versions.SelectMany(version => version.Variants).Distinct(StringComparer.Ordinal)
          .OrderBy(variant => variant.Length == 0 ? 0 : 1),
    ];
    return variants.Count == 0 ? [""] : variants;
  }
}

/// The catalogue as index.json lists it, in its order.
internal sealed record InternalCatalogIndex(IReadOnlyList<CatalogMod> Mods) {
  /// The mod of the catalogue that an installed package is of: the one whose id is the
  /// identity of the package without its variant (what follows #), whatever the case of the
  /// ASCII letters; null when the catalogue has no such mod.
  public CatalogMod? Find(string identity) {
    string id = identity.Split('#')[0];
    return Mods.FirstOrDefault(mod => CliPackageNames.AreEqual(mod.Id, id));
  }
}

internal class CatalogUnavailableException(
    string message, Exception? inner = null, string code = CliErrorCodes.PkgIndexUnavailable)
    : Lip.Sdk.LipException(code, message, inner);

internal static class ModCatalogClient {
  public const string BaseUrl = "https://levimc.org/api/v5/mods/";

  public static string DetailUrl(string id) => $"{BaseUrl}{id.Trim('/')}/index.json";
}

/// How the mods of Resources are ordered: the orders of levimc.org/mods, in its order.
internal enum CatalogSort {
  /// The order of index.json; with a search, the best match first, then that order.
  Relevance,

  /// The most popular first (CatalogPopularity), then the last updated.
  Popularity,

  /// The last updated first, then the most popular.
  Updated,

  /// The last created first, then the most popular.
  Newest,
}

/// How popular the mods of the catalogue are, as every client of the catalogue tells it.
///
/// Among the N mods of index.json, a mod has k mods above it: the more of how many mods have
/// more stars and how many have more downloads (a mod whose downloads index.json does not
/// count has none). Its percentile is k / N, from 0 for a mod that none is above. Its heat is
/// the geometric mean of the stars and of the downloads that are k-th among those of every
/// mod, each sorted from the most: round(sqrt((S[k] + 1) * (D[k] + 1))) - 1, rounded half
/// away from zero. So heat never goes up with k, and is never above that of the mod itself.
internal static class CatalogPopularity {
  /// Where a mod ranks: how many mods are above it, its percentile and its heat.
  public readonly record struct Rank(int Above, double Percentile, long Heat);

  /// The rank of each mod among mods, given by their stars and their downloads (null for not
  /// counted), in their order. Stars and downloads below 0 count as 0, as reading index.json
  /// leaves them (protocol/lip-catalog.7.scd, "Members").
  public static IReadOnlyList<Rank> Ranks(IReadOnlyList<(long Stars, long? Downloads)> mods) {
    long[] own = [.. mods.Select(mod => Math.Max(mod.Stars, 0))];
    long[] counts = [.. mods.Select(mod => Math.Max(mod.Downloads ?? 0, 0))];
    long[] stars = [.. own.OrderDescending()];
    long[] downloads = [.. counts.OrderDescending()];
    return [
      .. mods.Select((_, i) => {
        int k = Math.Max(Above(stars, own[i]), Above(downloads, counts[i]));
        double mean = Math.Sqrt(((double)stars[k] + 1.0) * ((double)downloads[k] + 1.0));
        return new Rank(
            k, (double)k / mods.Count, (long)Math.Round(mean, MidpointRounding.AwayFromZero) - 1);
      }),
    ];
  }

  /// The mods of the catalogue, in their order, each with its percentile and its heat among
  /// them.
  public static IReadOnlyList<CatalogMod> Ranked(IReadOnlyList<CatalogMod> mods) {
    IReadOnlyList<Rank> ranks = Ranks([.. mods.Select(mod => (mod.Stars, mod.Downloads))]);
    return [
      .. mods.Select((mod, i) => mod with {
        Percentile = ranks[i].Percentile, Heat = ranks[i].Heat,
      }),
    ];
  }

  /// How many of values, ordered from the highest, are higher than value.
  private static int Above(long[] values, long value) {
    int low = 0;
    int high = values.Length;
    while (low < high) {
      int middle = (low + high) / 2;
      if (values[middle] > value) {
        low = middle + 1;
      } else {
        high = middle;
      }
    }

    return low;
  }
}

internal sealed record CatalogWorkspace(string? Game, string? Loader);

internal static class CatalogCompatibility {
  public const string Platform = "win-x64";

  internal static bool IsForServer(CatalogBuild build) =>
      build.Side == "server" && (build.Platform.Length == 0 || build.Platform == Platform);

  public static bool IsCompatible(
      CatalogVersion version, string variant, CatalogWorkspace workspace) {
    if (!version.Variants.Contains(variant)) {
      return false;
    }

    if (version.ServerGames is { } games && !RunsOn(games, workspace.Game)) {
      return false;
    }

    if (!version.ListsVariants) {
      return true;
    }

    return version.ServerBuilds(variant).Where(IsForServer).Any(
        build => build.Dependencies.All(dependency => {
          string id = dependency.Key.Split('#')[0];
          return CliPackageNames.AreEqual(id, CliDepKinds.LoaderId)
              ? ContainsLoader(dependency.Value, workspace.Loader)
              : !CliDepKinds.IsGameId(id) || version.ServerGames is not null
                  || ContainsGame(dependency.Value, workspace.Game);
        }));
  }

  private static bool RunsOn(IReadOnlyList<string> games, string? game) {
    if (game is null
        || !Semver.SemVersion.TryParse(game, Semver.SemVersionStyles.Any, out Semver.SemVersion? version)) {
      return false;
    }

    string release = $"{version.Major}.{version.Minor}.{version.Patch}";
    return games.Contains(release, StringComparer.Ordinal);
  }

  private static bool ContainsLoader(string range, string? installed) {
    if (installed is null) {
      return false;
    }

    return !Semver.SemVersionRange.TryParse(range, out _)
        || !Semver.SemVersion.TryParse(installed, Semver.SemVersionStyles.Any, out _)
        || Versions.Satisfies(installed, range);
  }

  private static bool ContainsGame(string range, string? installed) {
    if (installed is null) {
      return false;
    }

    if (!Semver.SemVersionRange.TryParse(range, out Semver.SemVersionRange? parsed)
        || !Semver.SemVersion.TryParse(installed, Semver.SemVersionStyles.Any, out Semver.SemVersion? ver)) {
      return true;
    }

    if (parsed.Contains(ver)) {
      return true;
    }

    // Release matches non-patch ranges even when installed is a patch version.
    if (ver.IsPrerelease && !range.Contains("-patch", StringComparison.OrdinalIgnoreCase)) {
      return parsed.Contains(new Semver.SemVersion(ver.Major, ver.Minor, ver.Patch));
    }

    return false;
  }
}

/// Which mods of the catalogue to select: those that have an entry for Side (when not null),
/// carry every tag of IncludeTags and none of ExcludeTags (tags as CatalogQuery.DisplayTags gives
/// them), and run on one of GameVersions (when there are any).
internal sealed record CatalogFilter(
    string? Side,
    IReadOnlyCollection<string> IncludeTags,
    IReadOnlyCollection<string> ExcludeTags,
    IReadOnlyCollection<string> GameVersions) {
  /// The license families (CatalogQuery.LicenseFamily) a mod must be under one of, when any.
  public IReadOnlyCollection<string> Licenses { get; init; } = [];

  /// The ids (CatalogQuery.DependencyKey) of the packages that the latest version of a mod must
  /// depend on, every one of them.
  public IReadOnlyCollection<string> IncludeDependencies { get; init; } = [];

  /// The ids of the packages that the latest version of a mod must not depend on.
  public IReadOnlyCollection<string> ExcludeDependencies { get; init; } = [];

  /// The categories (CatalogQuery.CategoriesOf) a mod must have one of, when any.
  public IReadOnlyCollection<string> Categories { get; init; } = [];

  public static CatalogFilter For(string? side) => new(side, [], [], []);

  public bool Matches(CatalogMod mod) {
    if (Side is not null && !mod.RunsOn(Side)) {
      return false;
    }

    if (GameVersions.Count > 0 && !mod.GameVersions.Any(GameVersions.Contains)) {
      return false;
    }

    if (Categories.Count > 0 && !CatalogQuery.CategoriesOf(mod).Any(Categories.Contains)) {
      return false;
    }

    if (Licenses.Count > 0 && !Licenses.Contains(CatalogQuery.LicenseFamily(mod))) {
      return false;
    }

    if (IncludeDependencies.Count > 0 || ExcludeDependencies.Count > 0) {
      HashSet<string> dependencies = [.. mod.Dependencies.Keys.Select(CatalogQuery.DependencyKey)];
      if (!IncludeDependencies.All(dependencies.Contains)
          || ExcludeDependencies.Any(dependencies.Contains)) {
        return false;
      }
    }

    if (IncludeTags.Count == 0 && ExcludeTags.Count == 0) {
      return true;
    }

    IReadOnlyList<string> tags = CatalogQuery.DisplayTags(mod);
    return IncludeTags.All(tags.Contains) && !ExcludeTags.Any(tags.Contains);
  }
}

/// A tag that groups other tags, as levimc.org/mods lists them first, with its names in English,
/// in Simplified Chinese and in Traditional Chinese.
internal sealed record InternalFeaturedTag(
    string Id, string Label, string ZhHans, string ZhHant, IReadOnlyList<string> Aliases);

/// Searching, filtering and ordering the mods of the catalogue, as levimc.org/mods does.
internal static class CatalogQuery {
  /// The featured tags of levimc.org/mods, in its order, with the tags that count as each:
  /// Modrinth's mod categories, with its ids and in its order
  /// (https://api.modrinth.com/v2/tag/category, project_type "mod"). The aliases are tags mods
  /// already use, the former featured tags (visual, teleport, anticheat, bugfix, protocol) among
  /// them, so that older manifests still group.
  public static IReadOnlyList<InternalFeaturedTag> FeaturedTags { get; } = [
    new("adventure", "Adventure", "冒险", "冒險", []),
    new("cursed", "Cursed", "奇奇怪怪", "奇奇怪怪", []),
    new("decoration", "Decoration", "装饰", "裝飾", []),
    new("economy", "Economy", "经济", "經濟", ["money"]),
    new("equipment", "Equipment", "装备", "裝備", []),
    new("food", "Food", "食物", "食物", []),
    new("game-mechanics", "Game mechanics", "游戏机制", "遊戲機制", ["gameplay", "vanilla-plus", "achievement"]),
    new("library", "Library", "库", "庫",
        ["api", "modapi", "nativeapi", "event", "export", "form", "pland:library"]),
    new("magic", "Magic", "魔法", "魔法", []),
    new("management", "Management", "管理", "管理",
        ["backup", "ban", "whitelist", "login", "command", "land", "checkbag", "anticheat",
          "antixray"]),
    new("minigame", "Minigame", "小游戏", "小遊戲", []),
    new("mobs", "Mobs", "生物", "生物", []),
    new("optimization", "Optimization", "优化", "優化", ["performance", "cleaner"]),
    new("social", "Social", "社交", "社交", ["chat"]),
    new("storage", "Storage", "存储", "儲存", []),
    new("technology", "Technology", "科技", "科技", ["redstone", "piston", "automation"]),
    new("transportation", "Transportation", "交通运输", "交通運輸", ["teleport", "tp", "waystones"]),
    new("utility", "Utility", "实用", "實用",
        ["tools", "essential", "inventory", "waila", "info-display", "tooltip", "recipe-viewer",
          "item-list", "visual", "hud", "sidebar", "shader", "replay", "recording", "bugfix",
          "fix", "protocol", "multiversion"]),
    new("worldgen", "World generation", "世界生成", "世界生成", ["terrain", "biome"]),
  ];

  private static readonly Dictionary<string, InternalFeaturedTag> _featured = FeaturedTags
      .SelectMany(tag => tag.Aliases.Append(tag.Id).Select(alias => (alias, tag)))
      .ToDictionary(pair => pair.alias, pair => pair.tag, StringComparer.Ordinal);

  // Tags nearly every mod carries, or that say what the side and the platform already do.
  private static readonly HashSet<string> _hidden = new(StringComparer.Ordinal) {
    "levilamina", "ll", "mod", "plugin", "native", "client", "server", "minecraft-bedrock",
  };

  /// The tags of a mod as they are shown and filtered: lower case, without the hidden ones, a
  /// tag of a featured group replaced by the id of the group, each once.
  public static IReadOnlyList<string> DisplayTags(CatalogMod mod) {
    List<string> tags = [];
    foreach (string raw in mod.Tags) {
      string tag = raw.Trim().ToLowerInvariant();
      if (tag.Length == 0 || _hidden.Contains(tag)
          || (!_featured.ContainsKey(tag)
              && (tag.StartsWith("platform:", StringComparison.Ordinal)
                  || tag.StartsWith("type:", StringComparison.Ordinal)))) {
        continue;
      }

      string shown = _featured.TryGetValue(tag, out InternalFeaturedTag? group) ? group.Id : tag;
      if (!tags.Contains(shown)) {
        tags.Add(shown);
      }
    }

    return tags;
  }

  /// The label of a tag as DisplayTags gives it.
  public static string Label(string tag) =>
      _featured.TryGetValue(tag, out InternalFeaturedTag? group) ? group.Label : tag;

  /// The categories of levimc.org/mods, in its order, with their labels: mod, modpack, addon
  /// (behavior or resource packs), world and library (a prerequisite library)
  /// (CatalogMod.Kinds).
  public static IReadOnlyList<(string Id, string Label)> Categories { get; } = [
    ("mod", "Mods"),
    ("modpack", "Modpacks"),
    ("addon", "Add-ons"),
    ("world", "Worlds"),
    ("library", "Libraries"),
  ];

  /// The ids of the categories of a mod (Categories): its kinds, else a mod.
  public static IReadOnlyList<string> CategoriesOf(CatalogMod mod) =>
      mod.Kinds.Count > 0 ? mod.Kinds : ["mod"];

  /// The id of the first category of a mod (CategoriesOf).
  public static string Category(CatalogMod mod) => CategoriesOf(mod)[0];

  /// The license families of levimc.org/mods, in its order, with their labels.
  public static IReadOnlyList<(string Id, string Label)> LicenseFamilies { get; } = [
    ("permissive", "Permissive"),
    ("weak-copyleft", "Weak copyleft"),
    ("copyleft", "Copyleft"),
    ("other", "Other"),
    ("none", "No license"),
  ];

  // Licenses GitHub cannot tell, read from the license files of the repositories, by
  // lower-case owner/repo, as levimc.org/mods overrides them.
  private static readonly Dictionary<string, string> _licenseOverrides = new(StringComparer.Ordinal) {
    ["copper-lamp/bschat"] = "AGPL-3.0",
    ["ieckseyr/hologramlib"] = "MIT",
  };

  /// The SPDX id of the license of a mod as levimc.org/mods shows it, or null without one.
  public static string? LicenseOf(CatalogMod mod) {
    string[] parts = mod.Id.ToLowerInvariant().Split('/');
    return parts.Length >= 2
        && _licenseOverrides.TryGetValue($"{parts[^2]}/{parts[^1]}", out string? license)
        ? license
        : mod.License is { Length: > 0 } ? mod.License : null;
  }

  /// The id of the license family of a mod (LicenseFamilies).
  public static string LicenseFamily(CatalogMod mod) {
    if (LicenseOf(mod) is not { } license) {
      return "none";
    }

    string id = license.ToUpperInvariant();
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

  /// What dependencies are compared by: the id of the package, in lower case, without a variant.
  public static string DependencyKey(string id) => id.Split('#')[0].ToLowerInvariant();

  /// Whether a tag, as DisplayTags gives it, is a featured tag.
  public static bool IsFeatured(string tag) => _featured.ContainsKey(tag);

  /// The label of a category, by its id; the id for what is none.
  public static string CategoryLabel(string category) {
    foreach ((string id, string label) in Categories) {
      if (id == category) {
        return label;
      }
    }

    return category;
  }

  /// The label of a license family, by its id; the id for what is none.
  public static string LicenseFamilyLabel(string family) {
    foreach ((string id, string label) in LicenseFamilies) {
      if (id == family) {
        return label;
      }
    }

    return family;
  }

  /// The mods of the catalogue that the filter selects and that match the search, ordered by
  /// sort (CatalogSort). What the orders leave equal is in the order of index.json, then
  /// ordered by the id in lower case.
  public static IReadOnlyList<CatalogMod> Select(
      InternalCatalogIndex index, string search, CatalogFilter filter, CatalogSort sort) {
    IReadOnlyDictionary<CatalogMod, int>? scores = Scores(index, search);
    List<(CatalogMod Mod, int Order, int Score)> matches = [];
    for (int i = 0; i < index.Mods.Count; i++) {
      CatalogMod mod = index.Mods[i];
      int score = 0;
      if ((scores is null || scores.TryGetValue(mod, out score)) && filter.Matches(mod)) {
        matches.Add((mod, i, score));
      }
    }

    IOrderedEnumerable<(CatalogMod Mod, int Order, int Score)> ordered = sort switch {
      CatalogSort.Popularity => matches.OrderBy(m => m.Mod.Percentile)
          .ThenByDescending(m => m.Mod.Updated),
      CatalogSort.Updated => matches.OrderByDescending(m => m.Mod.Updated)
          .ThenBy(m => m.Mod.Percentile),
      CatalogSort.Newest => matches.OrderByDescending(m => m.Mod.Created)
          .ThenBy(m => m.Mod.Percentile),
      _ => matches.OrderByDescending(m => m.Score).ThenBy(m => m.Order),
    };
    return [
      .. ordered.ThenBy(m => m.Mod.Id.ToLowerInvariant(), StringComparer.Ordinal)
          .Select(m => m.Mod),
    ];
  }

  /// How well each mod of the catalogue that matches a search does, the higher the better, as
  /// levimc.org/mods scores it; null for an empty search.
  ///
  /// The search, in lower case, is split into words at white space and at , ， 、. A mod
  /// matches when every word is found in one of its fields: its name, weighing 3; the path of
  /// its id after the host and its owner, 2; the names of its featured tags in every language
  /// and its tags, 2; its description, 1. A word adds the weight of each field it is found in
  /// times how well: 3 as a whole word, 2 at the start of a word, 1 anywhere (a word being a
  /// run of letters and digits). A mod whose name is the whole search gets 100 more.
  public static IReadOnlyDictionary<CatalogMod, int>? Scores(InternalCatalogIndex index, string search) {
    string query = search.Trim().ToLowerInvariant();
    if (query.Length == 0) {
      return null;
    }

    string[] words = [
      .. query.Split([',', '，', '、'])
          .SelectMany(part => part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
          .Distinct(StringComparer.Ordinal),
    ];
    Dictionary<CatalogMod, int> scores = new(ReferenceEqualityComparer.Instance);
    foreach (CatalogMod mod in index.Mods) {
      (string Text, int Weight)[] fields = SearchFields(mod);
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
        scores[mod] = total + (fields[0].Text == query ? 100 : 0);
      }
    }

    return scores;
  }

  /// The fields that a search finds a mod by, in lower case, with their weights (Scores).
  private static (string Text, int Weight)[] SearchFields(CatalogMod mod) {
    string path = string.Join(' ', mod.Id.Split('/').Skip(1));
    IEnumerable<string> labels = DisplayTags(mod)
        .Where(_featured.ContainsKey)
        .Select(tag => _featured[tag])
        .SelectMany(tag => (string[])[tag.Label, tag.ZhHans, tag.ZhHant]);
    IEnumerable<string> tags = mod.Tags
        .Select(tag => tag.Trim().ToLowerInvariant())
        .Where(tag => tag.Length > 0 && !_hidden.Contains(tag)
            && !tag.StartsWith("platform:", StringComparison.Ordinal)
            && !tag.StartsWith("type:", StringComparison.Ordinal));
    return [
      (mod.Name.ToLowerInvariant(), 3),
      ($"{path} {mod.Owner}".ToLowerInvariant(), 2),
      (string.Join(' ', labels.Concat(tags).Distinct(StringComparer.Ordinal)).ToLowerInvariant(), 2),
      (mod.Description.ToLowerInvariant(), 1),
    ];
  }

  /// How well a word is found in a text: 3 as a whole word, 2 at the start of a word, 1
  /// anywhere, 0 not at all.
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

  /// Whether a character is a letter or a digit of any kind.
  private static bool IsWordChar(char c) => char.GetUnicodeCategory(c) switch {
    UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter
        or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter
        or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber
        or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber => true,
    _ => false,
  };
}
