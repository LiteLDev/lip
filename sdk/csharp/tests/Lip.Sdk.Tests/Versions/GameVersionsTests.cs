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
}
