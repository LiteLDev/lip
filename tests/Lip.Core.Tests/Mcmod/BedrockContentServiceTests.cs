using System.Text.Json.Nodes;
using Lip.Core.Mcmod;
using Lip.Core.Mcmod.Install;
using Lip.Core.Mcmod.Lock;

namespace Lip.Core.Tests.Mcmod;

/// End-to-end tests of the assets of the types "mcpack", "mcaddon" and "mcworld", and of
/// activating packs (protocol/lip-workspace.md, "Bedrock content").
public class BedrockContentServiceTests {
  private const string Pkg = "example.com/pkg";
  private const string Bp = "11111111-1111-1111-1111-111111111111";
  private const string Rp = "22222222-2222-2222-2222-222222222222";
  private const string Mixed = "33333333-3333-3333-3333-333333333333";

  private static readonly OperationOptions _options = new();

  private readonly WorkspaceHarness _ws = new();

  private static string Manifest(string uuid, string types, string version = "[1, 0, 0]") =>
      $$"""
      {
        // A comment, as Bedrock allows.
        "format_version": 2,
        "header": { "name": "pack", "uuid": "{{uuid}}", "version": {{version}} },
        "modules": [ {{string.Join(", ", types.Split(',').Select(t => $$"""{ "type": "{{t}}" }"""))}} ],
      }
      """;

  private static byte[] Pack(string uuid, string types, string folder = "") => WorkspaceHarness.Zip(new() {
    [$"{folder}manifest.json"] = Manifest(uuid, types),
    [$"{folder}pack_icon.png"] = $"icon of {uuid}",
  });

  /// Installs a local package whose entry has the given assets, each (type, url, content).
  private async Task Install(params (string Type, string Url, byte[] Content)[] assets) {
    foreach ((_, string url, byte[] content) in assets) {
      _ws.AddDownload(url, content);
    }

    string list = string.Join(", ", assets.Select(a => $$"""
        { "type": "{{a.Type}}", "urls": [ "{{a.Url}}" ] }
        """));
    _ws.AddZip("pkg.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(Pkg, "1.0.0", $"\"assets\": [ {list} ]"),
    });
    await _ws.Service.Install(["pkg.zip"], _options);
  }

  /// The snapshot of the workspace, without the cache that downloads fill.
  private SortedDictionary<string, string> WorkspaceSnapshot() => new(
      _ws.Snapshot().Where(e => e.Key.StartsWith(_ws.Root, StringComparison.Ordinal))
          .ToDictionary(e => e.Key, e => e.Value),
      StringComparer.Ordinal);

  private JsonArray List(string relative) =>
      Assert.IsType<JsonArray>(JsonNode.Parse(_ws.Fs.File.ReadAllText(_ws.Path(relative))));

  private static IEnumerable<string> Ids(JsonArray list) =>
      list.Select(m => m!["pack_id"]!.GetValue<string>());

  [Fact]
  public async Task Install_Mcpack_PlacesByModuleTypeAndActivatesInLevelWorld() {
    // Arrange
    _ws.AddFile("server.properties", "server-name=x\nlevel-name= My World \n");

    // Act
    await Install(
        ("mcpack", "https://example.com/bp.mcpack", Pack(Bp, "data,script", "BP/")),
        ("mcpack", "https://example.com/rp.mcpack", Pack(Rp, "resources")));

    // Assert
    Assert.Equal($"icon of {Bp}",
        _ws.Fs.File.ReadAllText(_ws.Path($"behavior_packs/{Bp}/pack_icon.png")));
    Assert.True(_ws.Exists($"resource_packs/{Rp}/manifest.json"));
    Assert.False(_ws.Exists($"resource_packs/{Bp}/manifest.json"));
    JsonArray behavior = List("worlds/My World/world_behavior_packs.json");
    Assert.Equal([Bp], Ids(behavior));
    Assert.True(JsonNode.DeepEquals(JsonNode.Parse("[1, 0, 0]"), behavior[0]!["version"]));
    Assert.Equal([Rp], Ids(List("worlds/My World/world_resource_packs.json")));
    LockedPackage package = Assert.Single((await _ws.Lock()).Packages);
    Assert.Contains($"behavior_packs/{Bp}/manifest.json", package.Files);
    Assert.DoesNotContain(package.Files, f => f.StartsWith("worlds/", StringComparison.Ordinal));
  }

  [Fact]
  public async Task Install_MixedPack_WritesBothDirectoriesAndDefaultsToBedrockLevel() {
    // Act
    await Install(("mcpack", "https://example.com/m.mcpack", Pack(Mixed, "resources,data")));

    // Assert
    Assert.True(_ws.Exists($"behavior_packs/{Mixed}/manifest.json"));
    Assert.True(_ws.Exists($"resource_packs/{Mixed}/manifest.json"));
    Assert.Equal([Mixed], Ids(List("worlds/Bedrock level/world_behavior_packs.json")));
    Assert.Equal([Mixed], Ids(List("worlds/Bedrock level/world_resource_packs.json")));
  }

  [Fact]
  public async Task Install_SkinPack_WritesNothingAndActivatesNothing() {
    // Act
    await Install(("mcpack", "https://example.com/s.mcpack", Pack(Bp, "skin_pack")));

    // Assert
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path("behavior_packs")));
    Assert.False(_ws.Fs.Directory.Exists(_ws.Path("worlds")));
  }

  [Fact]
  public async Task Install_Mcaddon_WritesNestedMcpacksAndPackDirectories() {
    // Arrange: a nested .mcpack, and a directory pack with a directory inside it that has a
    // manifest.json of its own, which is part of that pack.
    byte[] addon = WorkspaceHarness.ZipBytes(new() {
      ["Addon_BP.mcpack"] = Pack(Bp, "data"),
      ["Addon_RP/manifest.json"] = System.Text.Encoding.UTF8.GetBytes(Manifest(Rp, "resources")),
      ["Addon_RP/sub/manifest.json"] = System.Text.Encoding.UTF8.GetBytes("{}"),
    });

    // Act
    await Install(("mcaddon", "https://example.com/a.mcaddon", addon));

    // Assert
    Assert.True(_ws.Exists($"behavior_packs/{Bp}/pack_icon.png"));
    Assert.True(_ws.Exists($"resource_packs/{Rp}/manifest.json"));
    Assert.True(_ws.Exists($"resource_packs/{Rp}/sub/manifest.json"));
    Assert.Equal([Bp], Ids(List("worlds/Bedrock level/world_behavior_packs.json")));
    Assert.Equal([Rp], Ids(List("worlds/Bedrock level/world_resource_packs.json")));
  }

  [Fact]
  public async Task Install_McaddonWithoutPack_FailsAndChangesNothing() {
    // Arrange
    _ws.AddDownload("https://example.com/a.mcaddon", WorkspaceHarness.Zip(new() { ["x.txt"] = "x" }));
    _ws.AddZip("pkg.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(Pkg, "1.0.0", """
          "assets": [ { "type": "mcaddon", "urls": [ "https://example.com/a.mcaddon" ] } ]
          """),
    });
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    McmodInstallException ex = await Assert.ThrowsAsync<McmodInstallException>(
        () => _ws.Service.Install(["pkg.zip"], _options));

    // Assert
    Assert.Contains("holds no pack", ex.Message);
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Install_McpackWithoutValidManifest_FailsAndChangesNothing() {
    // Arrange
    _ws.AddDownload("https://example.com/p.mcpack", WorkspaceHarness.Zip(new() {
      ["manifest.json"] = """{ "header": { "uuid": "not-a-uuid", "version": [1, 0, 0] } }""",
    }));
    _ws.AddZip("pkg.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(Pkg, "1.0.0", """
          "assets": [ { "type": "mcpack", "urls": [ "https://example.com/p.mcpack" ] } ]
          """),
    });
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    McmodInstallException ex = await Assert.ThrowsAsync<McmodInstallException>(
        () => _ws.Service.Install(["pkg.zip"], _options));

    // Assert
    Assert.Contains("manifest.json of a pack", ex.Message);
    Assert.Equal(before, WorkspaceSnapshot());
  }

  [Fact]
  public async Task Install_McworldAndPack_WritesWorldByLevelNameAndActivatesInBoth() {
    // Arrange
    byte[] world = WorkspaceHarness.Zip(new() {
      ["Castle/level.dat"] = "level",
      ["Castle/levelname.txt"] = "Castle: Siege\nsecond line",
      ["Castle/db/CURRENT"] = "db",
      ["Castle/world_behavior_packs.json"] = """[ { "pack_id": "own", "version": [0, 1, 0] } ]""",
    });

    // Act
    await Install(
        ("mcworld", "https://example.com/castle.mcworld", world),
        ("mcpack", "https://example.com/bp.mcpack", Pack(Bp, "data")));

    // Assert
    Assert.Equal("db", _ws.Fs.File.ReadAllText(_ws.Path("worlds/Castle_ Siege/db/CURRENT")));
    Assert.Equal(["own", Bp], Ids(List("worlds/Castle_ Siege/world_behavior_packs.json")));
    Assert.Equal([Bp], Ids(List("worlds/Bedrock level/world_behavior_packs.json")));
    LockedPackage package = Assert.Single((await _ws.Lock()).Packages);
    Assert.DoesNotContain(package.Files, f => f.StartsWith("worlds/", StringComparison.Ordinal));
  }

  [Fact]
  public async Task Install_McworldWhoseWorldExists_KeepsTheWorld() {
    // Arrange
    _ws.AddFile("worlds/castle/level.dat", "played");
    byte[] world = WorkspaceHarness.Zip(new() { ["level.dat"] = "new", ["db/x"] = "x" });

    // Act: without levelname.txt, the world is named by the URL.
    await Install(("mcworld", "https://example.com/dl/castle.mcworld?x=1", world));

    // Assert
    Assert.Equal("played", _ws.Fs.File.ReadAllText(_ws.Path("worlds/castle/level.dat")));
    Assert.False(_ws.Exists("worlds/castle/db/x"));
  }

  [Fact]
  public async Task Uninstall_KeepsWorldAndRemovesItsPacksFromPackLists() {
    // Arrange
    _ws.AddFile("worlds/Bedrock level/world_behavior_packs.json",
        """[ { "pack_id": "other", "version": [1, 2, 3] } ]""");
    byte[] world = WorkspaceHarness.Zip(new() {
      ["level.dat"] = "level",
      ["levelname.txt"] = "Castle",
    });
    await Install(
        ("mcworld", "https://example.com/castle.mcworld", world),
        ("mcpack", "https://example.com/bp.mcpack", Pack(Bp, "data")),
        ("mcpack", "https://example.com/rp.mcpack", Pack(Rp, "resources")));
    Assert.Equal(["other", Bp], Ids(List("worlds/Bedrock level/world_behavior_packs.json")));

    // Act
    await _ws.Service.Uninstall([Pkg], _options);

    // Assert
    Assert.Equal(["other"], Ids(List("worlds/Bedrock level/world_behavior_packs.json")));
    Assert.Empty(List("worlds/Bedrock level/world_resource_packs.json"));
    Assert.False(_ws.Exists($"behavior_packs/{Bp}/manifest.json"));
    Assert.True(_ws.Exists("worlds/Castle/level.dat"));
  }

  [Fact]
  public async Task Install_PackAlreadyListed_UpdatesItsVersion() {
    // Arrange
    _ws.AddFile("worlds/Bedrock level/world_behavior_packs.json",
        $$"""[ { "pack_id": "{{Bp.ToUpperInvariant()}}", "version": [0, 9, 0] } ]""");

    // Act
    await Install(("mcpack", "https://example.com/bp.mcpack", Pack(Bp, "data")));

    // Assert
    JsonArray list = List("worlds/Bedrock level/world_behavior_packs.json");
    JsonNode member = Assert.Single(list)!;
    Assert.True(JsonNode.DeepEquals(JsonNode.Parse("[1, 0, 0]"), member["version"]));
  }

  [Fact]
  public async Task Install_PackListNotAnArray_FailsAndUndoesTheOperation() {
    // Arrange
    _ws.AddFile("worlds/Bedrock level/world_behavior_packs.json", """{ "not": "a list" }""");
    _ws.AddDownload("https://example.com/bp.mcpack", Pack(Bp, "data"));
    _ws.AddZip("pkg.zip", new() {
      ["lip.toml"] = WorkspaceHarness.LipToml(Pkg, "1.0.0", """
          "assets": [ { "type": "mcpack", "urls": [ "https://example.com/bp.mcpack" ] } ]
          """),
    });
    SortedDictionary<string, string> before = WorkspaceSnapshot();

    // Act
    McmodInstallException ex = await Assert.ThrowsAsync<McmodInstallException>(
        () => _ws.Service.Install(["pkg.zip"], _options));

    // Assert
    Assert.Contains("not a JSON array", ex.Message);
    Assert.Equal(before, WorkspaceSnapshot());
  }
}
