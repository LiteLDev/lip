using Lip.Cli.Modules.Catalog;
using Lip.Cli.Tui.Widgets;

namespace Lip.Cli.Tui.Pages.GetMods;

/// Where the mods of Resources are listed.
public enum CatalogSource {
  LeviMC,
  CurseForge,
}

public enum FilterSection {
  Source,
  Category,
  GameVersion,
  Tags,
  License,
  Dependency,
}

public enum FilterState {
  Any,
  Included,
  Excluded,
}

public sealed record FilterValue(FilterSection Section, string Key, string Label, int? Count);

/// The filters of the Get mods page, delegating facet aggregation to Lip.Sdk.Catalog.Catalog.Facets.
public sealed class CatalogFilters {
  private const string Side = "server";

  public const string LeviMCKey = "levimc";
  public const string CurseForgeKey = "curseforge";

  private static readonly IReadOnlyList<(string Id, string Label)> s_categories = [
    ("mod", "Mods"),
    ("modpack", "Modpacks"),
    ("addon", "Add-ons"),
    ("world", "Worlds"),
    ("library", "Libraries"),
  ];

  private static readonly IReadOnlyList<(string Id, string Label)> s_licenseFamilies = [
    ("permissive", "Permissive"),
    ("weak-copyleft", "Weak copyleft"),
    ("copyleft", "Copyleft"),
    ("other", "Other"),
    ("none", "No license"),
  ];

  private static readonly Dictionary<string, string> s_featuredLabels =
      Catalog.FeaturedTags.ToDictionary(
          t => t.Id,
          t => t.Labels.GetValueOrDefault("en", t.Id),
          StringComparer.Ordinal);

  private readonly Dictionary<FilterSection, HashSet<string>> _included = [];
  private readonly Dictionary<FilterSection, HashSet<string>> _excluded = [];

  public CatalogFilters() {
    foreach (FilterSection section in Enum.GetValues<FilterSection>()) {
      _included[section] = new HashSet<string>(StringComparer.Ordinal);
      _excluded[section] = new HashSet<string>(StringComparer.Ordinal);
    }
  }

  public IReadOnlyList<FilterValue> Values { get; private set; } = [];

  public HashSet<FilterSection> Expanded { get; } = [];

  public int Revision { get; private set; }

  public CatalogSource Source { get; private set; } = CatalogSource.LeviMC;

  public int Count => Enum.GetValues<FilterSection>().Sum(CountOf);

  public int CountOf(FilterSection section) =>
      section == FilterSection.Source ? (Source == CatalogSource.LeviMC ? 0 : 1)
          : !Applies(section) ? 0
          : _included[section].Count + _excluded[section].Count;

  private bool Applies(FilterSection section) =>
      Source == CatalogSource.LeviMC
      || section is not (FilterSection.Category or FilterSection.License
          or FilterSection.Dependency);

  public static bool CanExclude(FilterSection section) =>
      section is FilterSection.Tags or FilterSection.Dependency;

  public static bool IsSingleChoice(FilterSection section) => section == FilterSection.Source;

  public FilterState StateOf(FilterValue value) =>
      value.Section == FilterSection.Source
          ? (SourceOf(value.Key) == Source ? FilterState.Included : FilterState.Any)
          : _included[value.Section].Contains(value.Key) ? FilterState.Included
          : _excluded[value.Section].Contains(value.Key) ? FilterState.Excluded
          : FilterState.Any;

  public void Cycle(FilterValue value) {
    if (value.Section == FilterSection.Source) {
      Source = SourceOf(value.Key);
      return;
    }

    switch (StateOf(value)) {
      case FilterState.Any:
        _included[value.Section].Add(value.Key);
        break;
      case FilterState.Included:
        _included[value.Section].Remove(value.Key);
        if (CanExclude(value.Section)) {
          _excluded[value.Section].Add(value.Key);
        }

        break;
      default:
        _excluded[value.Section].Remove(value.Key);
        break;
    }
  }

  public void Clear() {
    Source = CatalogSource.LeviMC;
    foreach (FilterSection section in Enum.GetValues<FilterSection>()) {
      _included[section].Clear();
      _excluded[section].Clear();
    }
  }

  public Query ToQuery(string text, string sort) {
    bool levimc = Source == CatalogSource.LeviMC;
    return new Query(
        text,
        levimc ? [.. _included[FilterSection.Category]] : [],
        [.. _included[FilterSection.GameVersion]],
        new Facet([.. _included[FilterSection.Tags]], [.. _excluded[FilterSection.Tags]]),
        levimc ? [.. _included[FilterSection.License]] : [],
        levimc ? [.. _included[FilterSection.Dependency]] : [],
        [],
        null,
        null,
        sort);
  }

  public IReadOnlyList<Package> FilterExcludedDeps(IReadOnlyList<Package> packages) {
    if (Source != CatalogSource.LeviMC || _excluded[FilterSection.Dependency].Count == 0) {
      return packages;
    }

    HashSet<string> excluded = _excluded[FilterSection.Dependency];
    return [
      .. packages.Where(p => !p.Deps.Keys.Any(
          k => excluded.Contains(k.Split('#')[0].ToLowerInvariant()))),
    ];
  }

  /// Builds filter values by delegating facet discovery/ordering to Lip.Sdk.Catalog.Catalog.Facets.
  public void Build(CatalogIndex index, IReadOnlyList<Package>? curseForge = null) {
    if (curseForge is null) {
      Source = CatalogSource.LeviMC;
    }

    List<Package> active = [
      .. (Source == CatalogSource.LeviMC ? index.Packages : curseForge ?? [])
          .Where(p => p.Side.Contains(Side, StringComparer.OrdinalIgnoreCase)),
    ];
    Facets facets = Catalog.Facets(active);

    // Compute per-facet counts for UI display using the SDK-provided facet keys.
    Dictionary<string, int> categoryCounts = new(StringComparer.Ordinal);
    Dictionary<string, int> gameCounts = new(StringComparer.Ordinal);
    Dictionary<string, int> tagCounts = new(StringComparer.Ordinal);
    Dictionary<string, int> licenseCounts = new(StringComparer.Ordinal);
    Dictionary<string, int> depCounts = new(StringComparer.Ordinal);
    Dictionary<string, string> depNames = new(StringComparer.Ordinal);
    foreach (Package p in active) {
      foreach (string c in Catalog.Categories(p)) {
        categoryCounts[c] = categoryCounts.GetValueOrDefault(c) + 1;
      }

      foreach (string g in (p.Games?.Server ?? []).Distinct(StringComparer.Ordinal)) {
        gameCounts[g] = gameCounts.GetValueOrDefault(g) + 1;
      }

      foreach (string t in p.Tags.Select(x => x.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal)) {
        tagCounts[t] = tagCounts.GetValueOrDefault(t) + 1;
      }

      string family = string.IsNullOrEmpty(p.LicenseFamily)
          ? Catalog.LicenseFamily(p.License ?? "")
          : p.LicenseFamily;
      licenseCounts[family] = licenseCounts.GetValueOrDefault(family) + 1;

      HashSet<string> seenDeps = new(StringComparer.Ordinal);
      foreach (string rawId in p.Deps.Keys.Select(k => k.Split('#')[0])) {
        string id = rawId.ToLowerInvariant();
        if (seenDeps.Add(id)) {
          depCounts[id] = depCounts.GetValueOrDefault(id) + 1;
        }

        depNames.TryAdd(id, Cells.BareName(rawId));
      }
    }

    List<FilterValue> values = [
      .. curseForge is null
          ? []
          : (FilterValue[])[
            new FilterValue(FilterSection.Source, LeviMCKey, "LeviMC", null),
            new FilterValue(FilterSection.Source, CurseForgeKey, "CurseForge", null),
          ],
      .. Source == CatalogSource.LeviMC
          ? s_categories.Select(c => new FilterValue(
              FilterSection.Category, c.Id, c.Label, categoryCounts.GetValueOrDefault(c.Id)))
          : [],
      .. facets.GameVersions.Select(g => new FilterValue(
          FilterSection.GameVersion, g, g, gameCounts.GetValueOrDefault(g))),
      .. facets.Tags.Select(t => new FilterValue(
          FilterSection.Tags, t, TagLabel(t), tagCounts.GetValueOrDefault(t))),
      .. Source == CatalogSource.LeviMC
          ? facets.License.Select(l => new FilterValue(
              FilterSection.License, l.Family, LicenseFamilyLabel(l.Family),
              licenseCounts.GetValueOrDefault(l.Family)))
          : [],
      .. Source == CatalogSource.LeviMC
          ? facets.Deps.Select(d => new FilterValue(
              FilterSection.Dependency, d, depNames.GetValueOrDefault(d, Cells.BareName(d)),
              depCounts.GetValueOrDefault(d)))
          : [],
    ];

    foreach (FilterSection section in Enum.GetValues<FilterSection>()
        .Where(section => section != FilterSection.Source && Applies(section))) {
      HashSet<string> shown = [
        .. values.Where(v => v.Section == section).Select(v => v.Key),
      ];
      foreach (string key in _included[section].Concat(_excluded[section])
          .Where(k => !shown.Contains(k)).Order(StringComparer.Ordinal)) {
        string label = section switch {
          FilterSection.Category => CategoryLabel(key),
          FilterSection.Tags => TagLabel(key),
          FilterSection.License => LicenseFamilyLabel(key),
          FilterSection.Dependency => Cells.BareName(key),
          _ => key,
        };
        int at = values.FindLastIndex(v => v.Section <= section) + 1;
        values.Insert(at, new FilterValue(section, key, label, 0));
      }
    }

    Values = values;
    Revision++;
  }

  public static string TagLabel(string tag) =>
      s_featuredLabels.GetValueOrDefault(tag, tag);

  public static string CategoryLabel(string category) =>
      s_categories.FirstOrDefault(c => c.Id == category).Label ?? category;

  public static string LicenseFamilyLabel(string family) =>
      s_licenseFamilies.FirstOrDefault(f => f.Id == family).Label ?? family;

  private static CatalogSource SourceOf(string key) =>
      key == CurseForgeKey ? CatalogSource.CurseForge : CatalogSource.LeviMC;
}
