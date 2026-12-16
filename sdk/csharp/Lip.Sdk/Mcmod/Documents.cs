using System.Text.Json;
using Semver;

namespace Lip.Sdk.Mcmod;

/// A version constraint used during resolution. Null wherever one is accepted means "any".
public interface IVersionConstraint {
  public bool IsSatisfiedBy(SemVersion version);
}

/// A package file (prot/lip.toml.5.scd), or the one prot/lip-compatibility.7.scd, "tooth.json"
/// derives from a tooth.json for an environment. Json is the package file as read (for lip.toml) or
/// the derived one.
public record PackageFileDocument {
  /// The package id.
  public required string Id { get; init; }

  public required SemVersion Version { get; init; }

  /// The entries of each variant ("" for the default variant), in document order.
  public required IReadOnlyDictionary<string, IReadOnlyList<PackageEntry>> Variants { get; init; }

  public required JsonElement Json { get; init; }

  /// The entry of a variant whose side and platform are those of the environment
  /// (prot/lip-package.7.scd, "Resolution" step 2), or null. No two entries of one variant have
  /// the same side and platform, so there is at most one.
  public PackageEntry? SelectEntry(string variant, LipEnvironment environment) =>
      Variants.TryGetValue(variant, out IReadOnlyList<PackageEntry>? entries)
          ? entries.FirstOrDefault(e => e.Contains(environment))
          : null;
}

/// An entry of a package file (lip.schema.toml, the items of "variants"). Json is the entry as
/// written, which the state file records (prot/state.json.5.scd).
///
/// Dependencies, PreserveFiles and RemoveFiles are its "deps", "preserve" and "purge".
/// Dependencies holds no virtual dependency; Modpack is whether "deps" has "@modpack"
/// (prot/lip.toml.5.scd).
public record PackageEntry {
  public required McmodSide Side { get; init; }

  public required string Platform { get; init; }

  public IReadOnlyList<PackageDependency> Dependencies { get; init; } = [];

  public bool Modpack { get; init; }

  public IReadOnlyList<EntryAsset> Assets { get; init; } = [];

  public IReadOnlyList<PathGlob> PreserveFiles { get; init; } = [];

  public IReadOnlyList<PathGlob> RemoveFiles { get; init; } = [];

  public Hooks Hooks { get; init; } = new();

  public required JsonElement Json { get; init; }

  public bool Contains(LipEnvironment environment) =>
      Side == environment.Side && Platform == environment.Platform;

  /// The index of the asset of type "mcmod", or null.
  public int? McmodAsset {
    get {
      for (int i = 0; i < Assets.Count; i++) {
        if (Assets[i].Type == AssetType.Mcmod) {
          return i;
        }
      }

      return null;
    }
  }
}

/// A dependency (prot/lip-package.7.scd, "Resolution"): the source of the key, and the range of
/// the value.
public record PackageDependency(Ref Source, VersionRange Range);

/// The virtual dependencies of "deps" (prot/lip.toml.5.scd, "Keys").
public static class VirtualDependency {
  /// The key that marks the entry of a modpack.
  public const string Modpack = "@modpack";

  /// The key that marks a prerequisite library; it has no effect on resolution.
  public const string Library = "@library";

  /// The only value of a defined fake dependency (Modpack, Library).
  public const string ModpackRange = "*";

  /// Whether a key of "deps" is a fake dependency: it starts with "@" (prot/lip-package.7.scd,
  /// "Dependency kinds"). It names no package.
  public static bool Is(string key) => key.StartsWith('@');

  /// Whether a fake dependency is one that prot/ defines (Modpack, Library). Any other is
  /// ignored, whatever its value.
  public static bool IsDefined(string key) => key is Modpack or Library;

  /// Why a member of "deps" with a fake key is not valid, or null when it is valid: a defined one
  /// must have the value "*"; any other is ignored.
  public static string? Problem(string key, string range) =>
      IsDefined(key) && range != ModpackRange
          ? $"the value of '{key}' must be \"{ModpackRange}\", not '{range}'"
          : null;
}

public enum AssetType {
  Self,
  Zip,
  Mcmod,
  Mcpack,
  Mcaddon,
  Mcworld,
}

public static class AssetTypeExtensions {
  /// Whether the asset is Bedrock content (prot/lip-workspace.7.scd, "Bedrock content").
  public static bool IsBedrockContent(this AssetType type) =>
      type is AssetType.Mcpack or AssetType.Mcaddon or AssetType.Mcworld;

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
/// the archive of the package that an embedded asset is (prot/lip.toml.5.scd, "Keys"), or null;
/// an embedded asset has no Urls.
public record EntryAsset(
    AssetType Type,
    IReadOnlyList<string> Urls,
    IReadOnlyList<EntryPlacement> Placements,
    string? Src = null) {
  /// The name of the file the asset is, for messages and for the world name of an "mcworld"
  /// asset (prot/lip-workspace.7.scd, "Bedrock content"): the first URL, or the src.
  public string Origin => Src ?? (Urls.Count > 0 ? Urls[0] : "");

  /// Where the asset comes from, for messages: its URLs, or its file in the archive of the
  /// package.
  public string DescribeOrigin() => Src is { } src
      ? $"embedded in the package as '{src}'"
      : $"from {string.Join(" or ", Urls)}";
}

public enum PlacementForm {
  File,
  Directory,
  Glob,
}

/// A member of the "place" of an asset, whose form Src decides (lip.schema.toml "place").
public record EntryPlacement(string Src, string Dest) {
  public PlacementForm Form =>
      PathGlob.HasMetacharacters(Src) ? PlacementForm.Glob
      : Src == "" || Src.EndsWith('/') ? PlacementForm.Directory
      : PlacementForm.File;
}

public record Hooks {
  public IReadOnlyList<string> PreInstall { get; init; } = [];

  public IReadOnlyList<string> PostInstall { get; init; } = [];

  public IReadOnlyList<string> PreUninstall { get; init; } = [];

  public IReadOnlyList<string> PostUninstall { get; init; } = [];
}
