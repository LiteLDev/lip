using System.Text;
using System.Text.Json.Nodes;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Lock;
using CurseForgeApi = Lip.Sdk.Mcmod.CurseForge;

namespace Lip.Sdk.Tests.Mcmod;

/// End-to-end tests of the sources of CurseForge (prot/lip-package.7.scd, "CurseForge"), over a
/// fake CurseForge API.
public class CurseForgeTests {
  private const string Bp = "11111111-1111-1111-1111-111111111111";
  private const string Rp = "22222222-2222-2222-2222-222222222222";

  private static readonly OperationOptions _options = new();

  private readonly WorkspaceHarness _ws = new();

  private static byte[] Pack(string uuid, string module) => WorkspaceHarness.ZipBytes(new() {
    ["manifest.json"] = Encoding.UTF8.GetBytes($$"""
        { "header": { "uuid": "{{uuid}}", "version": [1, 0, 0] }, "modules": [ { "type": "{{module}}" } ] }
        """),
  });

  private static byte[] Addon(string uuid) => WorkspaceHarness.ZipBytes(new() {
    [$"Addon/manifest.json"] = Encoding.UTF8.GetBytes($$"""
        { "format_version": 2, "header": { "name": "a", "uuid": "{{uuid}}", "version": [1, 0, 0] },
          "modules": [ { "type": "data" } ] }
        """),
  });

  /// A file of the API: (id, fileName, releaseType, required dependencies, gameVersions), with a
  /// download URL unless downloadable is false.
  private static JsonObject File(
      long id,
      string fileName,
      int releaseType = 1,
      long[]? deps = null,
      bool downloadable = true,
      string[]? games = null,
      string? date = null) =>
      new() {
        ["fileDate"] = date,
        ["gameVersions"] = new JsonArray([.. (games ?? []).Select(g => (JsonNode)g)]),
        ["id"] = id,
        ["isAvailable"] = true,
        ["fileName"] = fileName,
        ["releaseType"] = releaseType,
        ["downloadUrl"] = downloadable ? $"https://edge.forgecdn.net/files/{id}/{fileName}" : null,
        ["dependencies"] = new JsonArray([
          .. (deps ?? []).Select(d => (JsonNode)new JsonObject { ["modId"] = d, ["relationType"] = 3 }),
          new JsonObject { ["modId"] = 999, ["relationType"] = 2 },
        ]),
      };

  /// Makes the API describe a project with its files, and makes the download URL of each file
  /// serve content.
  private void AddProject(long project, byte[] content, int gameId = 78022, params JsonObject[] files) =>
      AddProject(_ws, project, content, gameId, files);

  private static void AddProject(
      WorkspaceHarness ws, long project, byte[] content, int gameId = 78022, params JsonObject[] files) {
    ws.CurseForgeApi[$"https://api.curseforge.com/v1/mods/{project}"] = new JsonObject {
      ["data"] = new JsonObject { ["id"] = project, ["gameId"] = gameId, ["name"] = $"P{project}" },
    }.ToJsonString();
    ws.CurseForgeApi[$"https://api.curseforge.com/v1/mods/{project}/files?index=0&pageSize=50"] =
        new JsonObject { ["data"] = new JsonArray([.. files]) }.ToJsonString();
    foreach (JsonObject file in files) {
      if (file["downloadUrl"]?.GetValue<string>() is string url) {
        ws.AddDownload(url, content);
      }
    }
  }

  [Fact]
  public async Task Install_DependencyOfLipToml_InstallsNewestReleaseAndItsRequiredDependencies() {
    // Arrange: a beta newer than the release, which a range does not select.
    AddProject(100, Addon(Bp), files: [
      File(30, "A.mcaddon", releaseType: 2),
      File(20, "A.mcaddon", deps: [200]),
      File(10, "A.mcaddon"),
    ]);
    AddProject(200, WorkspaceHarness.ZipBytes(new() {
      ["manifest.json"] = Encoding.UTF8.GetBytes($$"""
          { "header": { "uuid": "{{Rp}}", "version": [1, 0, 0] }, "modules": [ { "type": "resources" } ] }
          """),
    }), files: [File(40, "B.mcpack")]);
    _ws.AddZip("pkg.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(
          "example.com/pkg", "1.0.0", """ "deps": { "curseforge.com/100": ">=10.0.0" } """),
    });

    // Act
    await _ws.Service.Install(["pkg.zip"], _options);

    // Assert
    Assert.True(_ws.Exists($"behavior_packs/{Bp}/manifest.json"));
    Assert.True(_ws.Exists($"resource_packs/{Rp}/manifest.json"));
    LockFile lockFile = await _ws.Lock();
    LockedPackage a = Assert.Single(lockFile.Packages, p => p.Id == "curseforge.com/100");
    Assert.Equal("20.0.0", a.Version);
    Assert.Null(a.Commit);
    Assert.Equal("curseforge.com/100", a.Source);
    Assert.Equal("40.0.0", Assert.Single(lockFile.Packages, p => p.Id == "curseforge.com/200").Version);
    Assert.DoesNotContain(lockFile.Packages, p => p.Id == "curseforge.com/999");
  }

  [Fact]
  public async Task Install_Version_InstallsThatFileEvenABeta() {
    // Arrange
    AddProject(100, Addon(Bp), files: [File(30, "A.mcaddon", releaseType: 2), File(20, "A.mcaddon")]);

    // Act
    await _ws.Service.Install(["curseforge.com/100@30.0.0-beta"], _options);

    // Assert
    Assert.Equal("30.0.0-beta", Assert.Single((await _ws.Lock()).Packages).Version);
  }

  [Fact]
  public async Task Update_NewFile_ReplacesPackageWithoutCommit() {
    // Arrange
    AddProject(100, Addon(Bp), files: [File(20, "A.mcaddon")]);
    await _ws.Service.Install(["curseforge.com/100"], _options);
    AddProject(100, Addon(Bp), files: [File(21, "A.mcaddon"), File(20, "A.mcaddon")]);
    _ws.Restart();

    // Act
    await _ws.Service.Update([], _options);

    // Assert
    Assert.Equal("21.0.0", Assert.Single((await _ws.Lock()).Packages).Version);
  }

  [Fact]
  public async Task Install_ProjectOfAnotherGame_NoCandidate() {
    // Arrange
    AddProject(100, Addon(Bp), gameId: 432, files: [File(20, "A.mcaddon")]);

    // Act / Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install(["curseforge.com/100"], _options));
    Assert.Contains("not one of Minecraft Bedrock", ex.ToString(), StringComparison.Ordinal);
  }

  [Fact]
  public async Task Install_NoDownloadableFile_NoCandidateAndSaysToDownloadIt() {
    // Arrange: a file CurseForge does not let other programs download, and a .jar file.
    AddProject(100, Addon(Bp), files: [File(20, "A.mcaddon", downloadable: false), File(19, "A.jar")]);

    // Act / Assert
    InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
        () => _ws.Service.Install(["curseforge.com/100"], _options));
    Assert.Contains("download it from the website", ex.ToString(), StringComparison.Ordinal);
  }

  [Fact]
  public async Task Install_GameVersions_SelectsNewestFileOfTheGameOfTheWorkspace() {
    // Arrange: the workspace has the game 1.21.0; the newest file is for 26.60 only.
    WorkspaceHarness ws = new(withGame: true) {
      ServerBuilds = """{ "server/win-x64": ["1.26.60.06", "1.21.0.03"] }""",
    };
    AddProject(ws, 100, Addon(Bp), files: [
      File(30, "A.mcaddon", games: ["26.60", "26.62"]),
      File(20, "A.mcaddon", games: ["1.21.2", "1.20.80"]),
      File(10, "A.mcaddon", games: ["1.20.80"]),
    ]);

    // Act
    await ws.Service.Install(["curseforge.com/100"], _options);

    // Assert
    LockedPackage package = Assert.Single(
        (await ws.Lock()).Packages, p => p.Id == "curseforge.com/100");
    Assert.Equal("20.0.0", package.Version);
    Assert.Equal(">=1.21.0 <1.21.10 || >=1.20.80 <1.20.90",
        package.Manifest.GetProperty("variants").GetProperty("")[0].GetProperty("deps")
            .GetProperty(BedrockServer.Repository).GetString());
  }

  [Fact]
  public async Task Install_NoFileOfTheGameOfTheWorkspace_Fails() {
    // Arrange
    WorkspaceHarness ws = new(withGame: true) {
      ServerBuilds = """{ "server/win-x64": ["1.26.60.06", "1.21.0.03"] }""",
    };
    AddProject(ws, 100, Addon(Bp), files: [File(30, "A.mcaddon", games: ["26.60"])]);

    // Act / Assert: the game stays as it is; installing a package of CurseForge is no setup.
    DependencyResolutionException ex = await Assert.ThrowsAsync<DependencyResolutionException>(
        () => ws.Service.Install(["curseforge.com/100"], _options));
    Assert.Contains(ex.Hints, h => h.Contains("lip setup", StringComparison.Ordinal));
    LockFile lockFile = await ws.Lock();
    Assert.DoesNotContain(lockFile.Packages, p => p.Id == "curseforge.com/100");
    Assert.Equal(WorkspaceHarness.GameVersion,
        Assert.Single(lockFile.Packages, p => p.Id == BedrockServer.Repository).Version);
  }

  [Fact]
  public async Task Install_FileOfSplitRelease_InstallsEveryPackOfTheRelease() {
    // Arrange: a behavior pack and a resource pack uploaded together, and an older addon.
    AddProject(100, Addon(Bp), files: [
      File(21, "Frontline_RP_v1.2.mcpack", date: "2026-01-01T10:05:00Z"),
      File(20, "Frontline_BP_v1.2.mcpack", deps: [200], date: "2026-01-01T10:00:00.123Z"),
      File(10, "Old.mcaddon"),
    ]);
    _ws.AddDownload("https://edge.forgecdn.net/files/21/Frontline_RP_v1.2.mcpack", Pack(Rp, "resources"));
    AddProject(200, Pack("33333333-3333-3333-3333-333333333333", "data"), files: [File(40, "C.mcpack")]);

    // Act
    await _ws.Service.Install(["curseforge.com/100@20.0.0"], _options);

    // Assert
    Assert.True(_ws.Exists($"behavior_packs/{Bp}/manifest.json"));
    Assert.True(_ws.Exists($"resource_packs/{Rp}/manifest.json"));
    LockFile lockFile = await _ws.Lock();
    Assert.Equal("20.0.0", Assert.Single(lockFile.Packages, p => p.Id == "curseforge.com/100").Version);
    Assert.Contains(lockFile.Packages, p => p.Id == "curseforge.com/200");
  }

  [Fact]
  public async Task Update_FileOfSplitRelease_KeepsEveryPackOfTheRelease() {
    // Arrange: the resource pack of the release is uploaded after the behavior pack is installed.
    JsonObject b = File(20, "Furnicraft [B].mcpack", date: "2026-01-01T10:00:00Z");
    AddProject(100, Pack(Bp, "data"), files: [b]);
    await _ws.Service.Install(["curseforge.com/100"], _options);
    AddProject(100, Pack(Bp, "data"), files: [
      File(21, "Furnicraft [R].mcpack", date: "2026-01-01T10:05:00Z"),
      (JsonObject)b.DeepClone(),
    ]);
    _ws.AddDownload("https://edge.forgecdn.net/files/21/Furnicraft [R].mcpack", Pack(Rp, "resources"));
    _ws.Restart();

    // Act
    await _ws.Service.Update([], _options);

    // Assert
    Assert.Equal("21.0.0", Assert.Single((await _ws.Lock()).Packages).Version);
    Assert.True(_ws.Exists($"behavior_packs/{Bp}/manifest.json"));
    Assert.True(_ws.Exists($"resource_packs/{Rp}/manifest.json"));
  }

  [Theory]
  [InlineData("Frontline_BP_v1.2.mcpack", "Frontline_RP_v1.2.mcpack", 1, "26.60", 5, true)]
  [InlineData("Furnicraft [B].mcpack", "Furnicraft [R].mcpack", 1, "26.60", 0, true)]
  [InlineData("Ships Behavior Pack 1.0.MCPACK", "ships-resources-pack-1.0.mcpack", 1, "26.60", 30, true)]
  [InlineData("Furniture Lite.mcpack", "Furniture Full.mcpack", 1, "26.60", 0, false)]
  [InlineData("X_BP.mcpack", "X_RP.mcpack", 1, "26.50", 0, false)]
  [InlineData("X_BP.mcpack", "X_RP.mcpack", 1, "26.60", 31, false)]
  [InlineData("X_BP.mcpack", "X_RP.mcpack", 2, "26.60", 0, false)]
  [InlineData("X_BP.mcpack", "X.mcaddon", 1, "26.60", 0, false)]
  [InlineData("BP.mcpack", "RP.mcpack", 1, "26.60", 0, false)]
  public async Task Load_FilesReleasedTogether_AreAssetsOfEachOther(
      string first, string second, int secondReleaseType, string secondGame, int minutes, bool together) {
    // Arrange
    WorkspaceHarness ws = new();
    AddProject(ws, 100, [], files: [
      File(20, first, games: ["26.60"], date: "2026-01-01T10:00:00Z"),
      File(21, second, releaseType: secondReleaseType, games: [secondGame],
          date: new DateTimeOffset(2026, 1, 1, 10, minutes, 0, TimeSpan.Zero).ToString("O")),
    ]);

    // Act
    CurseForgeApi project = await CurseForgeApi.Load(
        "curseforge.com/100", url => Task.FromResult(ws.CurseForgeApi[url]));

    // Assert
    foreach (Semver.SemVersion version in project.Versions) {
      System.Text.Json.JsonElement assets = project.PackageFile(version)!.Value
          .GetProperty("variants").GetProperty("")[0].GetProperty("assets");
      Assert.Equal(together ? 2 : 1, assets.GetArrayLength());
    }
  }

  [Theory]
  [InlineData(new[] { "26.60", "26.62", "26.63" }, ">=1.26.60 <1.26.70")]
  [InlineData(new[] { "1.21.130", "26.60", "1.21.132", "26.0.02", "26.0", "1.21" },
      ">=1.26.60 <1.26.70 || >=1.26.0 <1.26.10 || >=1.21.130 <1.21.140 || >=1.21.0 <1.21.10")]
  [InlineData(new[] { "1.6", "Java 1.20", "26", "1.2.3.4" }, ">=1.6.0 <1.6.10")]
  [InlineData(new string[0], null)]
  public void GameRange_GameLinesFromHighestToLowest(string[] games, string? expected) =>
      Assert.Equal(expected, CurseForgeApi.GameRange(
          System.Text.Json.JsonSerializer.SerializeToElement(new { gameVersions = games })));

  [Theory]
  [InlineData("curseforge.com/100", true)]
  [InlineData("CurseForge.com/100", true)]
  [InlineData("curseforge.com/0100", false)]
  [InlineData("curseforge.com/0", false)]
  [InlineData("curseforge.com/minecraft-bedrock/addons/x", false)]
  [InlineData("www.curseforge.com/100", false)]
  public void IsRepository_MatchesProjectIdsOnly(string location, bool expected) =>
      Assert.Equal(expected, CurseForgeApi.IsRepository(location));

  // Without an API key, which the SDK has none of its own, nothing is read.
  [Fact]
  public async Task Get_WithoutAnApiKey_ThrowsArchiveUnavailableException() {
    ArchiveUnavailableException ex = await Assert.ThrowsAsync<ArchiveUnavailableException>(
        () => CurseForgeApi.Get($"{CurseForgeApi.ApiUrl}/mods/7", apiKey: ""));

    Assert.Contains("no CurseForge API key", ex.Message);
  }
}
