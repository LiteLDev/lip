using System.Text.Json;
using Semver;

namespace Lip.Sdk.Internal.Mcmod;

/// A package file (protocol/lip.toml.5.scd), or the one protocol/lip-compatibility.7.scd, "tooth.json"
/// derives from a tooth.json for an environment. Json is the package file as read (for lip.toml) or
/// the derived one.
internal record PackageFileDocument {
  /// The package id.
  public required string Id { get; init; }

  public required SemVersion Version { get; init; }

  /// The entries of each variant ("" for the default variant), in document order.
  public required IReadOnlyDictionary<string, IReadOnlyList<PackageEntry>> Variants { get; init; }

  public required JsonElement Json { get; init; }

  /// The entry of a variant whose side and platform are those of the environment
  /// (protocol/lip-package.7.scd, "Resolution" step 2), or null. No two entries of one variant have
  /// the same side and platform, so there is at most one.
  public PackageEntry? SelectEntry(string variant, LipEnvironment environment) =>
      Variants.TryGetValue(variant, out IReadOnlyList<PackageEntry>? entries)
          ? entries.FirstOrDefault(e => e.Contains(environment))
          : null;
}

/// An entry of a package file (lip.schema.toml, the items of "variants"). Json is the entry as
/// written, which the state file records (protocol/state.json.5.scd).
///
/// Dependencies, PreserveFiles and RemoveFiles are its "deps", "preserve" and "purge".
/// Dependencies holds no fake dependency; Modpack is whether "deps" has "@modpack"
/// (protocol/lip-package.7.scd, "Dependency kinds").
internal record PackageEntry {
  public required McmodSide Side { get; init; }

  public required string Platform { get; init; }

  public IReadOnlyList<PackageDependency> Dependencies { get; init; } = [];

  public bool Modpack { get; init; }

  public IReadOnlyList<EntryAsset> Assets { get; init; } = [];

  public IReadOnlyList<PathGlob> PreserveFiles { get; init; } = [];

  public IReadOnlyList<PathGlob> RemoveFiles { get; init; } = [];

  public EntryHooks Hooks { get; init; } = new();

  public required JsonElement Json { get; init; }

  public bool Contains(LipEnvironment environment) =>
      Side == environment.Side && Platform == environment.Platform;
}

/// A dependency (protocol/lip-package.7.scd, "Resolution"): the source of the key, and the range of
/// the value.
internal record PackageDependency(Ref Source, VersionRange Range);

internal enum AssetType {
  Self,
  Zip,
  Mcmod,
  Mcpack,
  Mcaddon,
  Mcworld,
}

internal static class AssetTypeExtensions {
  /// Whether the asset type is built into the Core SDK ("self" and "zip"). All other asset types
  /// are delegated to IAssetHandler (protocol/lip-sdk.3.scd, "Host interfaces").
  public static bool IsBuiltIn(this AssetType type) =>
      type is AssetType.Self or AssetType.Zip;

  /// The "type" of the asset as lip.toml writes it.
  public static string ToToml(this AssetType type) => type switch {
    AssetType.Self => "self",
    AssetType.Zip => "zip",
    AssetType.Mcmod => "mcmod",
    AssetType.Mcpack => "mcpack",
    AssetType.Mcaddon => "mcaddon",
    _ => "mcworld",
  };
}

/// An asset of an entry (lip.schema.toml, the items of "assets"). Src is the path of the file of
/// the archive of the package that an embedded asset is (protocol/lip.toml.5.scd, "Keys"), or null;
/// an embedded asset has no Urls.
internal record EntryAsset(
    AssetType Type,
    IReadOnlyList<string> Urls,
    IReadOnlyList<EntryPlacement> Placements,
    string? Src = null) {
  /// Whether this asset type is natively handled by the Core SDK ("self" or "zip").
  public bool IsBuiltIn => Type.IsBuiltIn();

  /// The name of the file the asset is, for messages and for AssetPlanRequest.AssetHint: the first
  /// URL, or the src.
  public string Origin => Src ?? (Urls.Count > 0 ? Urls[0] : "");

  /// Where the asset comes from, for messages: its URLs, or its file in the archive of the
  /// package.
  public string DescribeOrigin() => Src is { } src
      ? $"embedded in the package as '{src}'"
      : $"from {string.Join(" or ", Urls)}";
}

internal enum PlacementForm {
  File,
  Directory,
  Glob,
}

/// A member of the "place" of an asset, whose form Src decides (lip.schema.toml "place").
internal record EntryPlacement(string Src, string Dest) {
  public PlacementForm Form =>
      PathGlob.HasMetacharacters(Src) ? PlacementForm.Glob
      : Src == "" || Src.EndsWith('/') ? PlacementForm.Directory
      : PlacementForm.File;
}

internal record EntryHooks {
  public IReadOnlyList<string> PreInstall { get; init; } = [];

  public IReadOnlyList<string> PostInstall { get; init; } = [];

  public IReadOnlyList<string> PreUninstall { get; init; } = [];

  public IReadOnlyList<string> PostUninstall { get; init; } = [];
}
