using Lip.Cli.Tui.Widgets;
using Lip.Core.Catalog;

namespace Lip.Cli.Tui.Pages.GetMods;

/// The sections of the filters, in the order they are shown.
public enum FilterSection {
  Source,
  Category,
  GameVersion,
  Tags,
  License,
  Dependency,
}

/// Whether mods are filtered by a value: not at all, to those that have it, or to those that do
/// not.
public enum FilterState {
  Any,
  Included,
  Excluded,
}

/// A value that mods are filtered by: a source, a category, a game version, a tag, a license
/// family or a dependency, with the number of mods for a server that have it; null for a source.
public sealed record FilterValue(FilterSection Section, string Key, string Label, int? Count);

/// The filters of the Get mods page: what the mods of Resources can be filtered by, and
/// what the user chose of it. The mods are filtered to those that have a build for a server,
/// the only side lip manages (protocol/lip.md, "Environment").
///
/// The source is one of LeviMC, the catalogue, and CurseForge, never both: the mods of each
/// are listed apart. LeviMC is the default one. A project of CurseForge has no category and no
/// license, and Resources does not list its dependencies, so its source has no such
/// filters.
public sealed class CatalogFilters {
  private const string Side = "server";

  /// The keys of the values of the sources.
  public const string LeviMCKey = "levimc";
  public const string CurseForgeKey = "curseforge";

  private readonly Dictionary<FilterSection, HashSet<string>> _included = [];
  private readonly Dictionary<FilterSection, HashSet<string>> _excluded = [];

  public CatalogFilters() {
    foreach (FilterSection section in Enum.GetValues<FilterSection>()) {
      _included[section] = new HashSet<string>(StringComparer.Ordinal);
      _excluded[section] = new HashSet<string>(StringComparer.Ordinal);
    }
  }

  /// The values, section by section.
  public IReadOnlyList<FilterValue> Values { get; private set; } = [];

  /// The sections whose values the filter panel shows; it shows the heading only of the others.
  public HashSet<FilterSection> Expanded { get; } = [];

  /// How many times the values were read from a catalogue.
  public int Revision { get; private set; }

  /// The source whose mods are listed.
  public CatalogSource Source { get; private set; } = CatalogSource.LeviMC;

  /// How many values are chosen that filter the mods of the source; the default source does
  /// not count.
  public int Count => Enum.GetValues<FilterSection>().Sum(CountOf);

  /// How many values of a section are chosen that filter the mods of the source.
  public int CountOf(FilterSection section) =>
      section == FilterSection.Source ? (Source == CatalogSource.LeviMC ? 0 : 1)
          : !Applies(section) ? 0
          : _included[section].Count + _excluded[section].Count;

  /// Whether the mods of the source can be filtered by the values of a section: a project of
  /// CurseForge has no category and no license, and Resources does not list its
  /// dependencies.
  private bool Applies(FilterSection section) =>
      Source == CatalogSource.LeviMC
      || section is not (FilterSection.Category or FilterSection.License
          or FilterSection.Dependency);

  /// Whether mods can be filtered to those that do not have a value of the section.
  public static bool CanExclude(FilterSection section) =>
      section is FilterSection.Tags or FilterSection.Dependency;

  /// Whether one value of the section is chosen, always: that of the source.
  public static bool IsSingleChoice(FilterSection section) => section == FilterSection.Source;

  public FilterState StateOf(FilterValue value) =>
      value.Section == FilterSection.Source
          ? (SourceOf(value.Key) == Source ? FilterState.Included : FilterState.Any)
          : _included[value.Section].Contains(value.Key) ? FilterState.Included
          : _excluded[value.Section].Contains(value.Key) ? FilterState.Excluded
          : FilterState.Any;

  /// The next state of a value: any, included, excluded where the section can be, and round.
  /// A source is chosen in place of the other one.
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

  /// Chooses nothing, and the default source.
  public void Clear() {
    Source = CatalogSource.LeviMC;
    foreach (FilterSection section in Enum.GetValues<FilterSection>()) {
      _included[section].Clear();
      _excluded[section].Clear();
    }
  }

  /// What CatalogQuery.Select filters the mods of the source by.
  public CatalogFilter ToFilter() {
    bool levimc = Source == CatalogSource.LeviMC;
    return new(
        Side, _included[FilterSection.Tags], _excluded[FilterSection.Tags],
        _included[FilterSection.GameVersion]) {
      Categories = levimc ? _included[FilterSection.Category] : [],
      Licenses = levimc ? _included[FilterSection.License] : [],
      IncludeDependencies = levimc ? _included[FilterSection.Dependency] : [],
      ExcludeDependencies = levimc ? _excluded[FilterSection.Dependency] : [],
    };
  }

  /// Reads the values from the mods of the source: from the catalogue, or from the projects of
  /// CurseForge read so far. The sources, LeviMC then CurseForge, when CurseForge can be read
  /// (curseForge is not null); for LeviMC, the categories in the order of levimc.org/mods,
  /// every one of them; the game versions, newest first; the featured tags in the order of
  /// levimc.org/mods, then the other tags, the most used first; for LeviMC, the license
  /// families and the dependencies, the most used first. Only what a mod for a server has,
  /// but the categories.
  /// What was chosen stays chosen, with no mod, when the mods no longer have it: until more
  /// projects of CurseForge are read, say, or for the other source. Without CurseForge, the
  /// source is LeviMC.
  public void Build(CatalogIndex index, IReadOnlyList<CatalogMod>? curseForge = null) {
    if (curseForge is null) {
      Source = CatalogSource.LeviMC;
    }

    Dictionary<string, int> categories = new(StringComparer.Ordinal);
    Dictionary<string, int> versions = new(StringComparer.Ordinal);
    Dictionary<string, int> tags = new(StringComparer.Ordinal);
    Dictionary<string, int> licenses = new(StringComparer.Ordinal);
    Dictionary<string, int> dependencies = new(StringComparer.Ordinal);
    Dictionary<string, string> dependencyNames = new(StringComparer.Ordinal);
    IEnumerable<CatalogMod> mods = Source == CatalogSource.LeviMC ? index.Mods : curseForge ?? [];
    foreach (CatalogMod mod in mods.Where(mod => mod.RunsOn(Side))) {
      foreach (string version in mod.GameVersions.Distinct(StringComparer.Ordinal)) {
        versions[version] = versions.GetValueOrDefault(version) + 1;
      }

      foreach (string tag in CatalogQuery.DisplayTags(mod)) {
        tags[tag] = tags.GetValueOrDefault(tag) + 1;
      }

      if (Source == CatalogSource.CurseForge) {
        continue;
      }

      foreach (string category in CatalogQuery.CategoriesOf(mod)) {
        categories[category] = categories.GetValueOrDefault(category) + 1;
      }
      string family = CatalogQuery.LicenseFamily(mod);
      licenses[family] = licenses.GetValueOrDefault(family) + 1;
      HashSet<string> seen = new(StringComparer.Ordinal);
      foreach (string id in mod.Dependencies.Keys) {
        string dependency = CatalogQuery.DependencyKey(id);
        if (seen.Add(dependency)) {
          dependencies[dependency] = dependencies.GetValueOrDefault(dependency) + 1;
          dependencyNames.TryAdd(dependency, Cells.BareName(id));
        }
      }
    }

    Values = [
      .. curseForge is null
          ? []
          : (FilterValue[])[
            new FilterValue(FilterSection.Source, LeviMCKey, "LeviMC", null),
            new FilterValue(FilterSection.Source, CurseForgeKey, "CurseForge", null),
          ],
      .. Source == CatalogSource.LeviMC
          ? CatalogQuery.Categories.Select(category => new FilterValue(
              FilterSection.Category, category.Id, category.Label,
              categories.GetValueOrDefault(category.Id)))
          : [],
      .. versions
          .OrderByDescending(v => VersionKey(v.Key), StringComparer.Ordinal)
          .Select(v => new FilterValue(FilterSection.GameVersion, v.Key, v.Key, v.Value)),
      .. CatalogQuery.FeaturedTags
          .Where(tag => tags.ContainsKey(tag.Id))
          .Select(tag => new FilterValue(FilterSection.Tags, tag.Id, tag.Label, tags[tag.Id])),
      .. tags
          .Where(tag => !CatalogQuery.IsFeatured(tag.Key))
          .OrderByDescending(tag => tag.Value).ThenBy(tag => tag.Key, StringComparer.Ordinal)
          .Select(tag => new FilterValue(FilterSection.Tags, tag.Key, tag.Key, tag.Value)),
      .. CatalogQuery.LicenseFamilies
          .Where(family => licenses.ContainsKey(family.Id))
          .Select(family => new FilterValue(
              FilterSection.License, family.Id, family.Label, licenses[family.Id])),
      .. dependencies
          .OrderByDescending(d => d.Value).ThenBy(d => d.Key, StringComparer.Ordinal)
          .Select(d => new FilterValue(
              FilterSection.Dependency, d.Key, dependencyNames[d.Key], d.Value)),
    ];
    // What was chosen and no mod has.
    List<FilterValue> values = [.. Values];
    foreach (FilterSection section in Enum.GetValues<FilterSection>()
        .Where(section => section != FilterSection.Source && Applies(section))) {
      HashSet<string> shown = [
        .. values.Where(value => value.Section == section).Select(value => value.Key),
      ];
      foreach (string key in _included[section].Concat(_excluded[section])
          .Where(key => !shown.Contains(key)).Order(StringComparer.Ordinal)) {
        string label = section switch {
          FilterSection.Category => CatalogQuery.CategoryLabel(key),
          FilterSection.Tags => CatalogQuery.Label(key),
          FilterSection.License => CatalogQuery.LicenseFamilyLabel(key),
          FilterSection.Dependency => Cells.BareName(key),
          _ => key,
        };
        int at = values.FindLastIndex(value => value.Section <= section) + 1;
        values.Insert(at, new FilterValue(section, key, label, 0));
      }
    }

    Values = values;
    Revision++;
  }

  private static CatalogSource SourceOf(string key) =>
      key == CurseForgeKey ? CatalogSource.CurseForge : CatalogSource.LeviMC;

  /// A version so that versions compare as their numbers do: each number padded.
  private static string VersionKey(string version) =>
      string.Join('.', version.Split('.').Select(part => part.PadLeft(6, '0')));
}
