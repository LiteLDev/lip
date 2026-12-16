using System.Text.Json;
using Lip.Sdk.Catalog;

namespace Lip.Sdk.Tests.Versions;

/// Game versions, one rule for the server and the client (prot/lip-package.7.scd, "Game
/// versions").
public class GameVersionsTests {
  [Theory]
  [InlineData("1.21.50.07", "1.21.50", "1.21.50-patch.7")]
  [InlineData("v1.21.50.7", "1.21.50", "1.21.50-patch.7")]
  [InlineData("V1.26.60", "1.26.60", null)]
  [InlineData("1.21.13001.0", "1.21.130", "1.21.130-patch.1")]
  [InlineData("1.21.13001", "1.21.130", "1.21.130-patch.1")]
  [InlineData("1.6.1.0", "1.6.1", "1.6.1-patch.0")]
  public void ParseGame_Build_IsReleaseAndPatch(string build, string release, string? patch) {
    Assert.Equal(new GameVersionNames(release, patch), GameVersions.ParseGame(build));
  }

  [Theory]
  [InlineData("")]
  [InlineData("1.21")]
  [InlineData("1.21.50.07.1")]
  [InlineData(" 1.21.50")]
  [InlineData("1.21.x")]
  [InlineData("vv1.21.50")]
  [InlineData("1.21.50-patch.1")]
  public void ParseGame_NotABuild_IsNull(string build) {
    Assert.Null(GameVersions.ParseGame(build));
  }

  [Theory]
  [InlineData("1.21.132.1", "1.21.132.01", true)]
  [InlineData("v1.21.132.1", "1.21.132.01", true)]
  [InlineData("1.21.132.1", "1.21.132", false)]
  [InlineData("1.21.132", "x", false)]
  public void GamesEqual_Builds_ComparesNumbers(string a, string b, bool equal) {
    Assert.Equal(equal, GameVersions.GamesEqual(a, b));
  }

  /// The builds of the server are named by the same rule as those of the client: the versions
  /// of the packages that conformance/server/packages.json lists are those that ParseGame gives
  /// for the builds of conformance/server/bds-versions.json.
  [Fact]
  public void ParseGame_ServerBuilds_AreThePackagesOfTheServer() {
    using JsonDocument packages = Conformance.Json("server", "packages.json");
    string json = File.ReadAllText(Conformance.PathOf("server", "bds-versions.json"));
    HashSet<string> named = [];
    foreach (string platform in new[] { "win-x64", "linux-x64" }) {
      foreach (GameVersionEntry build in GameVersionLists.Parse("server", platform, json)) {
        GameVersionNames names = GameVersions.ParseGame(build.Version)!;
        named.Add(names.Release);
        if (names.Patch is { } patch) {
          named.Add(patch);
        }
      }
    }

    Assert.Equal(
        packages.RootElement.GetProperty("packages").EnumerateArray()
            .Select(p => p.GetProperty("version").GetString()!).Order(StringComparer.Ordinal),
        named.Order(StringComparer.Ordinal));
  }

  [Theory]
  [InlineData("1.2.3", "1.2.3-rc.1", 1)]
  [InlineData("1.2.3-rc.10", "1.2.3-rc.9", 1)]
  [InlineData("v1.2.3", "1.2.3", 0)]
  [InlineData("1.2.3", "abc", 1)]
  [InlineData("1.10.0", "1.9.0", 1)]
  public void CompareSemverLike_Versions_OrdersByPrecedence(string a, string b, int sign) {
    Assert.Equal(sign, Math.Sign(VersionOrder.CompareSemverLike(a, b)));
  }

  [Theory]
  [InlineData("1.21.50", ">=1.21.50 <1.21.60", true)]
  [InlineData("v1.21.50", "1.21.*", true)]
  [InlineData("1.21.50", "not a range", false)]
  [InlineData("not a version", "*", false)]
  public void InRange_VersionAndRange_IsWhatLipReads(string version, string range, bool inRange) {
    Assert.Equal(inRange, VersionOrder.InRange(version, range));
  }

  /// conformance/versions/game.json: "parse", the release and the patch of each string; and
  /// "files", the builds of each list of levimc.org with their game versions.
  [Fact]
  public void GameFixture_ParseAndFiles_Agree() {
    using JsonDocument fixture = Conformance.Json("versions", "game.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement c in fixture.RootElement.GetProperty("parse").EnumerateArray()) {
      count++;
      string build = c.GetProperty("build").GetString()!;
      GameVersionNames? names = GameVersions.ParseGame(build);
      string? release = Conformance.StringOrNull(c, "release");
      string? patch = Conformance.StringOrNull(c, "patch");
      if (names?.Release != release || names?.Patch != patch) {
        failures.Add($"'{build}': {names?.Release}/{names?.Patch}, not {release}/{patch}");
      }
    }

    foreach (JsonElement f in fixture.RootElement.GetProperty("files").EnumerateArray()) {
      count++;
      string side = f.GetProperty("side").GetString()!;
      string platform = f.GetProperty("platform").GetString()!;
      string file = f.GetProperty("file").GetString()!;
      IReadOnlyList<GameVersionEntry> read = GameVersionLists.Parse(
          side, platform, File.ReadAllText(Conformance.PathOf(file.Split('/'))));
      string[] want = [
        .. f.GetProperty("builds").EnumerateArray().Select(b =>
            $"{b.GetProperty("build").GetString()}{(b.GetProperty("preview").GetBoolean() ? "*" : "")}"
            + $" {Conformance.StringOrNull(b, "release")} {Conformance.StringOrNull(b, "patch")}"),
      ];
      string[] got = [
        .. read.Select(b => $"{b.Version}{(b.Preview ? "*" : "")}"
            + $" {GameVersions.ParseGame(b.Version)?.Release} {GameVersions.ParseGame(b.Version)?.Patch}"),
      ];
      if (!want.SequenceEqual(got)) {
        failures.Add($"{side} {platform} builds: {Difference(want, got)}");
      }

      string[] wantVersions = [
        .. f.GetProperty("versions").EnumerateArray().Select(v =>
            $"{v.GetProperty("version").GetString()} {v.GetProperty("build").GetString()}"),
      ];
      string[] gotVersions = [
        .. GameVersionLists.GameVersionsOf(read).Select(v => $"{v.Version} {v.Build}"),
      ];
      if (!wantVersions.SequenceEqual(gotVersions)) {
        failures.Add($"{side} {platform} versions: {Difference(wantVersions, gotVersions)}");
      }
    }

    Conformance.AssertNone(failures, count, 29);
  }

  private static string Difference(string[] want, string[] got) {
    int at = 0;
    while (at < want.Length && at < got.Length && want[at] == got[at]) {
      at++;
    }

    return $"{want.Length} wanted, {got.Length} read; first difference at {at}:"
        + $" '{(at < want.Length ? want[at] : "")}' / '{(at < got.Length ? got[at] : "")}'";
  }
}
