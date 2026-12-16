using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flurl.Http;
using Lip.Sdk.Infrastructure;
using Semver;

namespace Lip.Sdk.Mcmod;

/// The builds list of the server of Minecraft (prot/lip-catalog.7.scd, "Versions of the game"):
/// a pure helper that reads the versions of the game that the list names. The SDK never installs
/// the server; the host does (Host.IGameProvider), and the engine plans the game as a virtual
/// dependency (VirtualGame), whose versions on the side server are those read here.
public sealed partial class BedrockServer {
  /// Where the builds list is.
  public const string BuildsUrl = "https://levimc.org/api/v5/mc/bds/versions/index.json";

  /// The platforms the server has builds for.
  private static readonly string[] _platforms = ["win-x64", "linux-x64"];

  /// The builds of each platform, in the order of the builds list.
  private readonly Dictionary<string, List<string>> _builds = [];

  private BedrockServer() {
  }

  /// The versions of the server, from highest to lowest: major.minor.patch of every build, and
  /// major.minor.patch-patch.N of every build major.minor.patch.N.
  public IReadOnlyList<SemVersion> Versions { get; private set; } = [];

  /// The versions that are not of one build only, from highest to lowest.
  public IEnumerable<SemVersion> ReleaseVersions => Versions.Where(v => !v.IsPrerelease);

  /// Downloads the builds list. Throws ArchiveUnavailableException when it cannot be obtained.
  public static async Task<string> Download() {
    RunTrace.Write("download", $"Downloading the builds of the server from {BuildsUrl}");
    try {
      return await BuildsUrl.WithTimeout(TimeSpan.FromSeconds(30)).GetStringAsync();
    }
    catch (FlurlHttpException ex) {
      throw new ArchiveUnavailableException(
          $"Could not download the list of the builds of the server from {BuildsUrl}, which"
          + " the game is installed from.", ex);
    }
  }

  /// Reads the builds list: a JSON object whose members "server/win-x64" and "server/linux-x64"
  /// are arrays of builds. Members and builds of another form are ignored. Throws
  /// ArchiveUnavailableException when it is not a JSON object.
  public static BedrockServer Parse(string json) {
    BedrockServer server = new();
    try {
      using JsonDocument document = JsonDocument.Parse(json);
      if (document.RootElement.ValueKind != JsonValueKind.Object) {
        throw new JsonException("The root is not an object.");
      }

      foreach (string platform in _platforms) {
        if (document.RootElement.TryGetProperty($"server/{platform}", out JsonElement builds)
            && builds.ValueKind == JsonValueKind.Array) {
          server._builds[platform] = [
            .. builds.EnumerateArray()
                .Where(b => b.ValueKind == JsonValueKind.String)
                .Select(b => b.GetString()!)
                .Where(b => BuildRegex().IsMatch(b)),
          ];
        }
      }
    }
    catch (JsonException ex) {
      throw new ArchiveUnavailableException(
          $"The list of the builds of the server at {BuildsUrl} is not a JSON object.", ex);
    }

    server.Versions = [
      .. server._builds.Values.SelectMany(builds => builds)
          .SelectMany(b => new[] { VersionOf(b), PatchVersionOf(b) }).Distinct()
          .OrderByDescending(v => v, SemVersion.PrecedenceComparer),
    ];
    return server;
  }

  /// Whether the builds list has a build of the version for the platform of a build of the
  /// game: win-x64 for windows, linux-x64 for linux.
  public bool HasBuild(GameBuild build, SemVersion version) =>
      Build(build == GameBuild.Linux ? "linux-x64" : "win-x64", version) is not null;

  /// The build of a platform that a version names: the first one in the builds list, or the one
  /// a version major.minor.patch-patch.N names; null when there is none.
  public string? Build(string platform, SemVersion version) =>
      _builds.GetValueOrDefault(platform)?.FirstOrDefault(
          b => (version.IsPrerelease ? PatchVersionOf(b) : VersionOf(b)).Equals(version));

  /// The version of a build: its first three numbers.
  private static SemVersion VersionOf(string build) {
    Match match = BuildRegex().Match(build);
    return new SemVersion(
        BigInteger.Parse(match.Groups[1].Value),
        BigInteger.Parse(match.Groups[2].Value),
        BigInteger.Parse(match.Groups[3].Value));
  }

  /// The version that names a build alone: major.minor.patch-patch.N for major.minor.patch.N.
  private static SemVersion PatchVersionOf(string build) => VersionOf(build).WithPrerelease(
      "patch", BigInteger.Parse(BuildRegex().Match(build).Groups[4].Value).ToString());

  [GeneratedRegex(@"^([0-9]+)\.([0-9]+)\.([0-9]+)\.([0-9]+)\z")]
  private static partial Regex BuildRegex();
}
