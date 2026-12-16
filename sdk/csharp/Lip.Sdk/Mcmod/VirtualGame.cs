using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Json;
using Lip.Sdk.Sources;
using Semver;

namespace Lip.Sdk.Mcmod;

/// The game of a workspace as the engine sees it: the virtual dependencies
/// github.com/LiteLDev/minecraft and github.com/LiteLDev/bds (prot/lip-package.7.scd,
/// "Dependency kinds"), which are never resolved from a repository and have no archive. The
/// engine plans the game as a package without files whose id is Id, and the state file records
/// it as its "game" (prot/state.json.5.scd); the host installs it (Host.IGameProvider).
public static class VirtualGame {
  /// The canonical package id of the game.
  public const string Id = "github.com/LiteLDev/minecraft";

  /// The legacy alias of Id, which takes a build hint as its variant.
  public const string LegacyId = "github.com/LiteLDev/bds";

  /// The build hint of the Linux server.
  public const string LinuxBuild = "linux";

  /// The build hint of the Windows server.
  public const string WindowsBuild = "windows";

  /// Whether a package id or location is the game: Id or LegacyId, compared ASCII
  /// case-insensitively.
  public static bool Is(string id) =>
      PackageNames.AreEqual(id, Id) || PackageNames.AreEqual(id, LegacyId);

  /// Whether a source names the game: a remote repository source of Id or LegacyId, whatever
  /// its variant and its ref.
  public static bool Is(Ref source) => source.Kind == RefKind.Spec && Is(source.Target);

  /// Whether a source is the legacy alias.
  public static bool IsLegacy(Ref source) =>
      source.Kind == RefKind.Spec && PackageNames.AreEqual(source.Target, LegacyId);

  /// The build hint of a source of the game: the variant of the legacy alias; "" for Id.
  public static string BuildHint(Ref source) => IsLegacy(source) ? source.Variant : "";

  /// The build hint of a variant of a location of the game. Throws FormatException when the
  /// variant is not allowed.
  internal static string CheckedBuildHint(string location, string variant, string key) {
    bool legacy = PackageNames.AreEqual(location, LegacyId);
    if (variant == "" || (legacy && variant is WindowsBuild or LinuxBuild)) {
      return variant;
    }

    throw new FormatException(legacy
        ? $"'{key}' is not a valid dependency: the variants of {LegacyId} are"
          + $" '{WindowsBuild}' and '{LinuxBuild}' only"
        : $"'{key}' is not a valid dependency: {Id} has no variants");
  }

  /// The source that the state file records the game by: Id, or LegacyId with the build hint.
  public static Ref SourceOf(string buildHint) =>
      Ref.Parse(buildHint == "" ? Id : $"{LegacyId}#{buildHint}", allowFile: false);

  /// The package file of a version of the game: one entry for the environment, without assets.
  public static JsonElement PackageFile(SemVersion version, LipEnvironment environment) {
    JsonObject file = new() {
      [PackageFormat.FormatKey] = PackageFormat.Format,
      ["id"] = Id,
      ["version"] = version.ToString(),
      ["info"] = new JsonObject {
        ["name"] = "Minecraft",
        ["description"] = "The game, which the host installs.",
      },
      ["variants"] = new JsonObject {
        [""] = new JsonArray(new JsonObject {
          ["side"] = environment.Side.ToSpecString(),
          ["platform"] = environment.Platform,
        }),
      },
    };
    return JsonSerializer.SerializeToElement(file, LipJsonContext.Default.JsonNode);
  }

  /// The game as a package of the state file in memory: a package without files.
  public static LockedPackage Locked(
      SemVersion version, string buildHint, bool isExplicit, LipEnvironment environment) => new() {
        Manifest = PackageFile(version, environment),
        Variant = "",
        Explicit = isExplicit,
        Source = SourceOf(buildHint).ToString(),
        Files = [],
      };

  /// The archive of the game: one without files.
  public static ArchiveHandle Archive(SemVersion version) => new($"{Id}@{version}", new NoFiles());

  private sealed class NoFiles : ISource {
    public IEnumerable<string> Keys => [];

    public Task<Stream> OpenRead(string key) =>
        throw new FileNotFoundException($"The game {Id} has no file '{key}'.");
  }
}
