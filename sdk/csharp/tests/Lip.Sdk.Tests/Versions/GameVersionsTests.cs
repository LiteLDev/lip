using System.Text.Json;

namespace Lip.Sdk.Tests.Versions;

/// Game versions, one rule for the server and the client (protocol/lip-package.7.scd, "Game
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

  /// tests/sdk/conformance/versions/game.json: "parse", the release and the patch of each string.
  [Fact]
  public void GameFixture_Parse_Agrees() {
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

    Conformance.AssertNone(failures, count, 15);
  }

  /// tests/sdk/conformance/catalog/clientgame.json: game builds satisfying version ranges (INV-SDK-001).
  [Fact]
  public void ClientGameFixture_Satisfies_Agrees() {
    using JsonDocument fixture = Conformance.Json("catalog", "clientgame.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement c in fixture.RootElement.GetProperty("cases").EnumerateArray()) {
      count++;
      string description = c.GetProperty("description").GetString()!;
      string game = c.GetProperty("game").GetString()!;
      string range = c.GetProperty("range").GetString()!;
      bool expected = c.GetProperty("satisfies").GetBoolean();
      bool actual = GameVersions.Satisfies(game, range);
      if (actual != expected) {
        failures.Add($"{description}: Satisfies('{game}', '{range}') = {actual}, not {expected}");
      }
    }

    Conformance.AssertNone(failures, count, 10);
  }
}
