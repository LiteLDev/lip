using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lip.Sdk.Json;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Sources;
using Semver;

namespace Lip.Sdk.Mcmod;

/// The game of a workspace as the engine sees it: the virtual dependencies
/// github.com/LiteLDev/minecraft and github.com/LiteLDev/bds (protocol/lip-package.7.scd,
/// "Dependency kinds"), which are never resolved from a repository and have no archive. The
/// engine plans the game as a package without files whose id is Id, and the state file records
/// it as its "game" (protocol/state.json.5.scd); the host installs it (Host.IGameProvider) and never
/// removes it.
internal static partial class VirtualGame {
  /// The canonical package id of the game.
  public const string Id = "github.com/LiteLDev/minecraft";

  /// The legacy alias of Id, with the same variants.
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

  /// The build hint of a source of the game: its variant, for either id.
  public static string BuildHint(Ref source) => source.Variant;

  /// The build hint of the game that a build hint h of a game dependency asks for on a side
  /// (protocol/lip-package.7.scd, "The game"): on the side server, "linux" for "linux" and
  /// "windows" otherwise, so that github.com/LiteLDev/minecraft is the Windows server as
  /// github.com/LiteLDev/bds was; on the side client, "".
  public static string GameBuildHint(string hint, McmodSide side) =>
      side != McmodSide.Server ? "" : hint == LinuxBuild ? LinuxBuild : WindowsBuild;

  /// The build hint of a variant of a location of the game. Throws FormatException when the
  /// variant is not allowed: either id takes "", "windows" and "linux".
  internal static string CheckedBuildHint(string location, string variant, string key) {
    if (variant is "" or WindowsBuild or LinuxBuild) {
      return variant;
    }

    throw new FormatException(
        $"'{key}' is not a valid dependency: the variants of {(Is(location) ? location : Id)}"
        + $" are '{WindowsBuild}' and '{LinuxBuild}' only");
  }

  /// The source that names the game of a build hint: Id, with the build hint as its variant.
  /// lip writes the game so, never as LegacyId.
  public static Ref SourceOf(string buildHint, string? version = null) =>
      Ref.Parse(Id + (buildHint == "" ? "" : $"#{buildHint}")
          + (version is null ? "" : $"@{version}"), allowFile: false);

  #region Builds

  /// Whether a string is a build of the game (protocol/lip-package.7.scd, "Game versions"): three or
  /// four decimal numbers separated by '.', optionally after 'v' or 'V'.
  public static bool IsBuild(string build) => BuildRegex().IsMatch(build);

  /// The release and the patch, null for a build without one, of a build (protocol/lip-package.7.scd,
  /// "Game versions"); null when the string is not a build.
  public static (SemVersion Release, SemVersion? Patch)? GameVersions(string build) {
    Match match = BuildRegex().Match(build);
    if (!match.Success) {
      return null;
    }

    BigInteger major = BigInteger.Parse(match.Groups[1].Value);
    BigInteger minor = BigInteger.Parse(match.Groups[2].Value);
    BigInteger patch = BigInteger.Parse(match.Groups[3].Value);
    BigInteger? fourth = match.Groups[4].Success ? BigInteger.Parse(match.Groups[4].Value) : null;
    if (patch >= 1000) {
      fourth = patch % 100;
      patch /= 100;
    }

    SemVersion release = new(major, minor, patch);
    return (release, fourth is { } d ? release.WithPrerelease("patch", d.ToString()) : null);
  }

  /// The version that the engine plans an installed build as: its patch, or its release when it
  /// has none. Null when the string is not a build.
  public static SemVersion? VersionOf(string build) =>
      GameVersions(build) is var (release, patch) ? patch ?? release : null;

  /// Whether a version is a game version of a build: its release or its patch.
  public static bool IsGameVersionOf(string build, SemVersion version) =>
      GameVersions(build) is var (release, patch)
      && (release.Equals(version) || (patch?.Equals(version) ?? false));

  /// Whether a game version satisfies a range (protocol/lip-package.7.scd, "Game versions"): the
  /// version a.b.c-patch.d stands for the build a.b.c.d, which satisfies a range when its release
  /// a.b.c does, or when its patch does, which only a range that names a patch admits.
  public static bool Satisfies(IVersionConstraint? range, SemVersion version) =>
      range is null || range.IsSatisfiedBy(version)
      || (IsPatch(version) && range.IsSatisfiedBy(version.WithoutPrereleaseOrMetadata()));

  /// Whether a version is the patch of a build: a.b.c-patch.d.
  public static bool IsPatch(SemVersion version) =>
      version.PrereleaseIdentifiers is [{ Value: "patch" }, _];

  /// A build of a version when no builds list names one: a.b.c for the release a.b.c, a.b.c.d
  /// for the patch a.b.c-patch.d.
  public static string BuildOf(SemVersion version) =>
      $"{version.Major}.{version.Minor}.{version.Patch}"
      + (version.IsPrerelease && version.PrereleaseIdentifiers is [{ Value: "patch" }, var d]
          ? $".{d.Value}"
          : "");

  /// A build with its build hint as the host and the engine tell it (Versions.GameVersion): its
  /// release and patch as GameVersions reads them; null when the string is not a build.
  public static Versions.GameVersion? Describe(string build, string buildHint) =>
      GameVersions(build) is var (release, patch)
          ? new Versions.GameVersion(build, release.ToString(), patch?.ToString(), buildHint)
          : null;

  /// The version that the engine plans a build that the host tells as: its patch, or its
  /// release when it has none, read from its build, or, when that is no build, from its patch
  /// or release; null when none is a version.
  public static SemVersion? VersionOf(Versions.GameVersion game) =>
      VersionOf(game.Build)
      ?? (SemVersion.TryParse(game.Patch ?? game.Release, SemVersionStyles.Strict, out SemVersion? v)
          ? v
          : null);

  [GeneratedRegex(@"^[vV]?([0-9]+)\.([0-9]+)\.([0-9]+)(?:\.([0-9]+))?\z")]
  private static partial Regex BuildRegex();

  #endregion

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

  /// The game as a package of the state file in memory: a package without files, explicit, as
  /// no operation removes it, whose source is Id for the Windows server and for the client, and
  /// Id#linux for the Linux server.
  /// Its version is the release of the version given (protocol/lip-package.7.scd, "Game versions").
  public static LockedPackage Locked(
      SemVersion version, string buildHint, LipEnvironment environment) => new() {
        Manifest = PackageFile(
            IsPatch(version) ? version.WithoutPrereleaseOrMetadata() : version, environment),
        Variant = "",
        Explicit = true,
        Ref = SourceOf(
            GameBuildHint(buildHint, environment.Side) == LinuxBuild ? LinuxBuild : "").ToString(),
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

/// An operation needs a game that the workspace does not have, and the game was not to be
/// installed or changed: the host has no game provider or no confirmer, or the user declined
/// (Host.IConfirmer.ConfirmGameAsync). Nothing changed.
internal class GameVersionUnsupportedException(string message)
    : LipException(ErrorCodes.PkgGameVersionUnsupported, message);
