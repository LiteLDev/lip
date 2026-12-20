using Lip.Cli.Internal;
using Lip.Sdk.Ids;

namespace Lip.Cli.Modules.Catalog;

/// A version of a variant of a mod for one side and platform, as a launcher plans with it:
/// what its entries for them depend on. LoaderRanges are the ranges of its dependencies on
/// LeviLamina; GameRanges those of its dependencies on the game (virtual dependencies,
/// protocol/lip-package.7.scd, "Dependency kinds"); OtherDependencies the rest. Games are the
/// versions of the game (a.b.c) that the catalogue derives for the side, empty when it gives
/// none.
internal sealed record CatalogFile(
    string Version,
    bool Prerelease,
    IReadOnlyDictionary<string, string> Dependencies,
    IReadOnlyList<string> LoaderRanges,
    IReadOnlyList<string> GameRanges,
    IReadOnlyDictionary<string, string> OtherDependencies,
    IReadOnlyList<string> Games,
    bool Modpack) {
  /// Whether LoaderRanges and GameRanges were inherited along the dependencies of a version
  /// that declares none of its own (CatalogVariants.Of with a lookup).
  public bool Inherited { get; init; }
}

/// A variant of a mod for one side and platform: its key ("" for the default variant), the
/// package argument that names it, and its versions that have an entry for them, newest first
/// by SemVer precedence.
internal sealed record CatalogVariant(
    string Key,
    string PackageArgument,
    IReadOnlyList<CatalogFile> Files) {
  /// The versions of the variant, newest first.
  public IReadOnlyList<string> Versions => [.. Files.Select(f => f.Version)];

  /// The ranges of the dependencies on LeviLamina of its versions, each once.
  public IReadOnlyList<string> LoaderRanges =>
      [.. Files.SelectMany(f => f.LoaderRanges).Distinct(StringComparer.Ordinal)];
}

/// The variants of a mod that a launcher or lip installs (protocol/lip-catalog.7.scd, "Offered
/// variants" and "Installing from the catalogue").
internal static class CatalogVariants {
  /// The id of LeviLamina.
  public const string LeviLamina = "github.com/LiteLDev/LeviLamina";

  /// Whether a key of "deps" (or an id or identity) names LeviLamina, whatever its variant.
  public static bool IsLeviLamina(string key) =>
      CliDepKinds.TryClassify(key.Trim()) is { Id: { } id } && CliPackageNames.AreEqual(id, LeviLamina);

  /// How deep Of walks the dependencies of a version to inherit ranges.
  private const int _maxInheritDepth = 8;

  /// The variants of a file of the catalogue that some version offers for side and platform
  /// (CatalogVersion.OfferedVariants), in the order of a launcher ("client", "", then the others
  /// by name), each with the versions that have an entry for side and platform.
  ///
  /// With lookup, which gives the file of the catalogue of a package id (null for none), a
  /// version that has no games and depends neither on LeviLamina nor on the game, but on other
  /// mods, inherits the ranges of its dependencies: breadth-first along them, in the order of
  /// their keys, each package once, to a depth of 8, each dependency counts with the newest of
  /// its versions in the range, and one that declares ranges is not walked further. A mod that
  /// only depends on another mod runs where that mod runs.
  public static IReadOnlyList<CatalogVariant> Of(
      CatalogDetail detail, string side, string platform,
      Func<string, CatalogDetail?>? lookup = null) {
    ArgumentNullException.ThrowIfNull(detail);
    List<string> names = [
      .. detail.Versions.SelectMany(v => v.OfferedVariants(side, platform))
          .Distinct(StringComparer.Ordinal)
          .OrderBy(n => n switch { "client" => 0, "" => 1, _ => 2 })
          .ThenBy(n => n, StringComparer.Ordinal),
    ];
    List<CatalogVariant> result = [];
    foreach (string key in names) {
      List<CatalogFile> files = [];
      foreach (CatalogVersion version in detail.Versions) {
        string name = version.Version.Trim();
        if (name.Length == 0 || files.Any(f => f.Version == name)
            || (side == "server" && version.Format != 4 && LegacyVariants.Base(key) is not null)) {
          continue;
        }

        if (FileOf(version, key, side, platform) is { } file) {
          files.Add(file);
        }
      }

      if (lookup is not null) {
        for (int i = 0; i < files.Count; i++) {
          CatalogFile f = files[i];
          if (f.Games.Count > 0 || f.LoaderRanges.Count > 0 || f.GameRanges.Count > 0
              || f.OtherDependencies.Count == 0) {
            continue;
          }

          (List<string> loader, List<string> game) =
              DependencyRanges(detail.Id, f.OtherDependencies, side, platform, lookup);
          if (loader.Count > 0 || game.Count > 0) {
            files[i] = f with { LoaderRanges = loader, GameRanges = game, Inherited = true };
          }
        }
      }

      if (files.Count > 0) {
        result.Add(new CatalogVariant(
            key, Ids.Identity(detail.Id.Split('#')[0].Trim(), key),
            [.. files.OrderByDescending(f => f.Version, Comparer<string>.Create(
                VersionOrder.CompareSemverLike))]));
      }
    }

    return result;
  }

  /// What the entries of a variant of a version for side and platform depend on; null when it
  /// has none for them.
  public static CatalogFile? FileOf(
      CatalogVersion version, string variant, string side, string platform) {
    ArgumentNullException.ThrowIfNull(version);
    List<CatalogBuild> builds = [
      .. version.Builds.Where(b => b.Variant == variant && b.Side == side
          && b.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase)),
    ];
    if (builds.Count == 0) {
      return null;
    }

    Dictionary<string, string> dependencies = new(StringComparer.Ordinal);
    Dictionary<string, string> others = new(StringComparer.Ordinal);
    List<string> loader = [];
    List<string> game = [];
    foreach (CatalogBuild build in builds) {
      foreach ((string rawKey, string rawRange) in build.Dependencies
          .OrderBy(p => p.Key, StringComparer.Ordinal)) {
        string key = rawKey.Trim();
        string range = rawRange.Trim();
        if (key.Length == 0 || range.Length == 0) {
          continue;
        }

        dependencies[key] = range;
        if (CliDepKinds.IsGameKey(key)) {
          AddOnce(game, range);
        } else if (IsLeviLamina(key)) {
          AddOnce(loader, range);
        } else {
          others[key] = range;
        }
      }
    }

    IReadOnlyList<string>? games = side == "server" ? version.ServerGames : version.ClientGames;
    string name = version.Version.Trim();
    return new CatalogFile(
        name, !VersionOrder.IsStable(name), dependencies, loader, game, others, games ?? [],
        builds.Any(b => b.Modpack));
  }

  /// The variant to install of a file of the catalogue for side and platform. For a version
  /// named that the file has, the first variant it offers. Otherwise, for the server, the
  /// variant that lip offers first (CatalogDetail.LatestVariant when the latest version offers
  /// it, else the first that version offers); for the client, the first variant of the newest
  /// version that offers any. Null when there is none.
  public static string? ChooseVariant(
      CatalogDetail detail, string? version, string side, string platform) {
    ArgumentNullException.ThrowIfNull(detail);
    string want = VersionOrder.NormalizeSemverInput(version ?? "");
    if (want.Length > 0 && detail.Versions.FirstOrDefault(v => string.Equals(
        VersionOrder.NormalizeSemverInput(v.Version), want,
        StringComparison.OrdinalIgnoreCase)) is { } named) {
      return named.OfferedVariants(side, platform).FirstOrDefault();
    }

    if (side == "server") {
      if (CatalogVersion.Latest(detail.Versions) is not { } latest) {
        return null;
      }

      IReadOnlyList<string> offered = latest.OfferedVariants(side, platform);
      return detail.LatestVariant is { } variant && offered.Contains(variant)
          ? variant
          : offered.FirstOrDefault();
    }

    return detail.Versions.Select(v => v.OfferedVariants(side, platform))
        .FirstOrDefault(offered => offered.Count > 0)?[0];
  }

  /// The ranges on LeviLamina and on the game of the first versions on each path along deps
  /// that declare any (Of).
  private static (List<string> Loader, List<string> Game) DependencyRanges(
      string self, IReadOnlyDictionary<string, string> deps, string side, string platform,
      Func<string, CatalogDetail?> lookup) {
    List<string> loader = [];
    List<string> game = [];
    HashSet<string> seen = new(StringComparer.Ordinal) { CliPackageNames.Fold(self.Split('#')[0]) };
    Queue<(string Key, string Range, int Depth)> queue = new();
    void Push(IReadOnlyDictionary<string, string> next, int depth) {
      foreach ((string key, string range) in next.OrderBy(p => p.Key, StringComparer.Ordinal)) {
        if (seen.Add(CliPackageNames.Fold(key))) {
          queue.Enqueue((key, range, depth));
        }
      }
    }

    Push(deps, 1);
    while (queue.TryDequeue(out (string Key, string Range, int Depth) node)) {
      DependencyKey? key = CliDepKinds.TryClassify(node.Key);
      if (key?.Id is null || lookup(key.Id) is not { } dependency) {
        continue;
      }

      IReadOnlyList<CatalogVariant> variants = Of(dependency, side, platform);
      CatalogVariant? variant = variants.FirstOrDefault(v => v.Key == (key.Variant ?? ""))
          ?? variants.FirstOrDefault();
      CatalogFile? file = variant?.Files.FirstOrDefault(f => VersionOrder.InRange(f.Version, node.Range));
      if (file is null) {
        continue;
      }

      if (file.LoaderRanges.Count > 0 || file.GameRanges.Count > 0) {
        foreach (string range in file.LoaderRanges) {
          AddOnce(loader, range);
        }

        foreach (string range in file.GameRanges) {
          AddOnce(game, range);
        }

        continue;
      }

      if (node.Depth < _maxInheritDepth) {
        Push(file.OtherDependencies, node.Depth + 1);
      }
    }

    return (loader, game);
  }

  private static void AddOnce(List<string> list, string value) {
    if (!list.Contains(value)) {
      list.Add(value);
    }
  }
}
