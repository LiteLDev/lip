using System.Text.Json;
using Flurl.Http;
using Lip.Sdk.Internal.Infrastructure;
using Semver;

namespace Lip.Sdk.Internal.Mcmod;

/// The builds list of the server of Minecraft (protocol/lip-catalog.7.scd, "Versions of the game"):
/// a pure helper that reads the versions of the game that the list names. The SDK never installs
/// the server; the host does (IGameProvider), and the engine plans the game as a virtual
/// dependency (VirtualGame), whose versions on the side server are those read here.
internal sealed class BedrockServer {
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
      CancellationToken cancellationToken = OperationScope.Token;
      using IFlurlResponse response = await HttpRetry.Send(
          () => HostContext.Request(BuildsUrl)
              .WithTimeout(TimeSpan.FromSeconds(30))
              .AllowHttpStatus("429,503")
              .GetAsync(cancellationToken: cancellationToken),
          cancellationToken);
      if (HttpRetry.IsRetryable(response.StatusCode)) {
        throw new ArchiveUnavailableException(
            $"Could not download the list of the builds of the server from {BuildsUrl}, which"
            + " the game is installed from.",
            new HttpRequestException(
                $"The server answered HTTP {response.StatusCode}.", null,
                (System.Net.HttpStatusCode)response.StatusCode));
      }

      return await response.GetStringAsync();
    }
    catch (FlurlHttpException ex) when (OperationScope.Token.IsCancellationRequested) {
      throw new OperationCanceledException(ex.Message, ex, OperationScope.Token);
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
                .Where(VirtualGame.IsBuild),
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
          .SelectMany(b => VirtualGame.GameVersions(b) is var (release, patch)
              ? new[] { release, patch }.OfType<SemVersion>()
              : [])
          .Distinct()
          .OrderByDescending(v => v, SemVersion.PrecedenceComparer),
    ];
    return server;
  }

  /// Whether the builds list has a build of the version for the platform of a build of the
  /// game: win-x64 for windows, linux-x64 for linux.
  public bool HasBuild(GameBuild build, SemVersion version) => Build(build, version) is not null;

  /// The build of a platform that a version names (protocol/lip-package.7.scd, "The server"): the
  /// first one in the builds list whose release or patch it is; null when there is none.
  public string? Build(string platform, SemVersion version) =>
      _builds.GetValueOrDefault(platform)?.FirstOrDefault(
          b => VirtualGame.IsGameVersionOf(b, version));

  /// The build of a build hint of the server ("windows" or "linux") that a version names.
  public string? Build(GameBuild build, SemVersion version) =>
      Build(build == GameBuild.Linux ? "linux-x64" : "win-x64", version);
}
