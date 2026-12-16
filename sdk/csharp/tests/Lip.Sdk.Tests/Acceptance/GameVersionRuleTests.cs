using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Tests.Acceptance;

/// One rule for the versions of the game, of the server and of the client alike (D4 of the SDK
/// alignment; prot/lip-package.7.scd, "The server"; prot/lip-catalog.7.scd, "Compatibility of
/// the client"): a build of 3 or 4 decimal numbers, optionally after v or V, is a build of the
/// release a.b.c and, when it has a fourth number d, of the patch a.b.c-patch.d; when c is 1000
/// or more, c is split into c / 100 and the rest, which is the d of the patch.
public sealed partial class GameVersionRuleTests : IDisposable {
  private const string PendingU3 =
      "pending #543 and #550: the D4 parser reads builds of 3 numbers, with a leading v and with"
      + " c >= 1000 as the client does; on main a build of the server has exactly 4 numbers";

  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public void Dispose() => _net.Dispose();

  /// The release and, if any, the patch that the rule gives a build; null when it is no build.
  private static (string Release, string? Patch)? Rule(string build) {
    Match match = BuildPattern().Match(build);
    if (!match.Success) {
      return null;
    }

    long[] numbers = [
      .. match.Groups["n"].Captures.Select(c => long.Parse(c.Value, CultureInfo.InvariantCulture)),
    ];
    (long a, long b, long c) = (numbers[0], numbers[1], numbers[2]);
    long? d = numbers.Length == 4 ? numbers[3] : null;
    if (c >= 1000) {
      (c, d) = (c / 100, c % 100);
    }

    string release = $"{a}.{b}.{c}";
    return (release, d is { } patch ? $"{release}-patch.{patch}" : null);
  }

  [GeneratedRegex(@"\A[vV]?(?<n>[0-9]+)\.(?<n>[0-9]+)\.(?<n>[0-9]+)(?:\.(?<n>[0-9]+))?\z")]
  private static partial Regex BuildPattern();

  /// Every version that the rule gives the builds.
  private static string[] Versions(IEnumerable<string> builds) => [
    .. builds.Select(Rule).OfType<(string Release, string? Patch)>()
        .SelectMany(v => v.Patch is { } patch ? new[] { v.Release, patch } : [v.Release])
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal),
  ];

  private static string BuildsList(IEnumerable<string> windows, IEnumerable<string> linux) =>
      new JsonObject {
        ["server/win-x64"] = new JsonArray([.. windows.Select(b => (JsonNode)b)]),
        ["server/linux-x64"] = new JsonArray([.. linux.Select(b => (JsonNode)b)]),
      }.ToJsonString();

  private static string[] Builds(JsonElement list) =>
      list.ValueKind == JsonValueKind.Array
          ? [.. list.EnumerateArray().Select(b => b.GetString()!)]
          : [];

  private async Task<string[]> VersionsOfTheGame() => [
    .. (await _ws.Client.PackageVersions(BedrockServer.Repository))
        .Select(v => v.ToString())
        .Order(StringComparer.Ordinal),
  ];

  /// The real builds list of the server: every build gives its release and its patch.
  [Fact]
  public async Task ServerBuilds_Real_FollowTheRule() {
    // Arrange
    string file = File.ReadAllText(Conformance.PathOf("server", "bds-versions.json"));
    _net.ServeServerBuilds(file);
    using JsonDocument list = JsonDocument.Parse(file);
    string[] windows = Builds(list.RootElement.GetProperty("server/win-x64"));
    string[] linux = Builds(list.RootElement.GetProperty("server/linux-x64"));

    // Act
    string[] versions = await VersionsOfTheGame();

    // Assert
    Assert.Equal(Versions(windows.Concat(linux)), versions);
  }

  /// The builds of the client, from the real lists of versions of the client
  /// (conformance/mc/gdk-versions.json, conformance/mc/android-versions.json), name the versions
  /// that the same builds name for the server: one rule for both.
  [Fact]
  public async Task ClientBuilds_Real_FollowTheSameRule() {
    // Arrange
    List<string> builds = [];
    using (JsonDocument gdk = Conformance.Json("mc", "gdk-versions.json")) {
      builds.AddRange(gdk.RootElement.EnumerateObject()
          .SelectMany(channel => channel.Value.EnumerateArray())
          .Select(v => v.GetProperty("version").GetString()!));
    }

    using (JsonDocument android = Conformance.Json("mc", "android-versions.json")) {
      builds.AddRange(android.RootElement.EnumerateObject()
          .SelectMany(abi => abi.Value.EnumerateArray())
          .Select(v => v.GetProperty("version").GetString()!));
    }

    // A build of a patch that another build of the platform has too names no package
    // (prot/lip-package.7.scd, "The server"), so each build is given once.
    string[] distinct = [
      .. builds.GroupBy(b => Rule(b)?.Patch ?? b, StringComparer.Ordinal).Select(g => g.First()),
    ];
    _net.ServeServerBuilds(BuildsList(distinct, []));

    // Act
    string[] versions = await VersionsOfTheGame();

    // Assert
    Assert.True(distinct.Length > 100, $"Only {distinct.Length} builds were read.");
    Assert.Equal(Versions(distinct), versions);
  }

  /// Builds that only the client has had so far: three numbers, a leading v or V, and c of 1000
  /// or more (prot/lip-catalog.7.scd: 1.21.13001.0 and 1.21.13001 are 1.21.130 and
  /// 1.21.130-patch.1).
  [Theory(Skip = PendingU3)]
  [InlineData("1.21.70", "1.21.70")]
  [InlineData("v1.21.50.07", "1.21.50 1.21.50-patch.7")]
  [InlineData("V1.21.60.10", "1.21.60 1.21.60-patch.10")]
  [InlineData("1.21.13001.0", "1.21.130 1.21.130-patch.1")]
  [InlineData("1.21.13001", "1.21.130 1.21.130-patch.1")]
  public async Task Builds_OfEveryShape_FollowTheRule(string build, string expected) {
    // Arrange
    _net.ServeServerBuilds(BuildsList([build], []));

    // Act
    string[] versions = await VersionsOfTheGame();

    // Assert
    Assert.Equal(expected.Split(' ').Order(StringComparer.Ordinal), versions);
    Assert.Equal(Versions([build]), versions);
  }

  /// Strings that are no build name no version.
  [Theory]
  [InlineData("1.21")]
  [InlineData("1.21.0.0.1")]
  [InlineData("x1.21.0.1")]
  [InlineData("1.21.a.1")]
  [InlineData("")]
  public async Task Builds_NotABuild_NameNoVersion(string notABuild) {
    // Arrange
    _net.ServeServerBuilds(BuildsList([notABuild, "1.21.0.03"], []));

    // Act
    string[] versions = await VersionsOfTheGame();

    // Assert
    Assert.Equal(["1.21.0", "1.21.0-patch.3"], versions);
  }
}
