using System.IO.Abstractions.TestingHelpers;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Flurl;
using Lip.Cli.Host;
using Lip.Cli.Tests.Infrastructure;
using Lip.Cli.Tests.Tui;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Moq;
using GameVersion = Lip.Sdk.Versions.GameVersion;
using IFileDownloader = Lip.Cli.Infrastructure.IFileDownloader;
using IUserInteraction = Lip.Cli.Infrastructure.IUserInteraction;

namespace Lip.Cli.Tests.Host;

/// Adoption of unowned content (protocol/lip-workspace.7.scd, "Adoption"), which leaves out the
/// directories that hold files of the server (protocol/lip-package.7.scd, "The server";
/// protocol/lip-compatibility.7.scd, "Packages of the server").
public sealed class AdoptionTests {
  private const string Record = ".lip/server-files.json";
  private const string Shipped = "fe9f8597-5454-481a-8730-8d070a8e2e58";
  private const string Mine = "11111111-2222-3333-4444-555555555555";
  private const string Other = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
  private const string Build = "1.26.70.3";

  private readonly RecordingFileSystem _fs = new();
  private readonly string _root;
  private byte[] _zip = [];

  public AdoptionTests() {
    _root = _fs.Path.GetFullPath("ws");
    _fs.Directory.CreateDirectory(_root);
  }

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  private string Full(string relative) => _fs.Path.Join(_root, relative);

  private void Add(string relative, string content) =>
      _fs.Inner.AddFile(Full(relative), new MockFileData(content));

  private static string Pack(string uuid, string type = "data") => $$"""
      {"format_version":2,"header":{"description":"resourcePack.vanilla_server.description",
      "name":"resourcePack.vanilla_server.name","uuid":"{{uuid}}","version":[0,0,1],
      "min_engine_version":[1,13,0],"pack_optimization_version":"0.1.0"},
      "modules":[{"type":"{{type}}","uuid":"79fccc3b-7bad-4f4f-aa97-d98108e6aa33","version":[0,0,1]}]}
      """;

  private void AddPack(string directory, string uuid) => Add($"{directory}/manifest.json", Pack(uuid));

  private void AddWorld(string directory, string? levelName = null) {
    Add($"worlds/{directory}/level.dat", "level");
    Add($"worlds/{directory}/db/000001.ldb", "data");
    if (levelName is not null) {
      Add($"worlds/{directory}/levelname.txt", levelName);
    }
  }

  private void AddGame(string hint = "windows", string packages = "") =>
      Add(".lip/state.json", $$"""
          { "format": 4, "side": "server", "platform": "win-x64",
            "game": { "build": "{{Build}}", "build_hint": "{{hint}}" }, "packages": [{{packages}}] }
          """);

  private void AddLegacyGame(string reference, params string[] files) =>
      Add(".lip/state.json", $$"""
          { "format": 4, "side": "server", "platform": "win-x64", "packages": [ {
            "manifest": { "format": 4, "id": "github.com/LiteLDev/bds", "version": "1.21.0",
              "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
            "variant": "", "explicit": true, "ref": "{{reference}}",
            "files": {{JsonSerializer.Serialize(files)}} } ] }
          """);

  private void AddRecord(params string[] files) =>
      Add(Record, JsonSerializer.Serialize(new { files }));

  private static byte[] Zip(params (string Path, string Content)[] files) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create)) {
      foreach ((string path, string content) in files) {
        using StreamWriter writer = new(zip.CreateEntry(path).Open());
        writer.Write(content);
      }
    }

    return stream.ToArray();
  }

  private void Cache(string directory, byte[] content) {
    string url =
        $"https://www.minecraft.net/bedrockdedicatedserver/{directory}/bedrock-server-{Build}.zip";
    string key = "http-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)));
    _fs.Inner.AddFile(_fs.Path.Join(LipDirectories.Cache, key), new MockFileData(content));
  }

  private async Task Install(params (string Path, string Content)[] files) {
    _zip = Zip(files);
    Mock<IFileDownloader> downloader = new();
    downloader
        .Setup(d => d.Download(It.IsAny<Url>(), It.IsAny<Action<byte[], Url>?>(), It.IsAny<bool>()))
        .ReturnsAsync(() => _zip);
    GameVersion game = Versions.ParseGame(Build)!;
    BdsGameProvider provider = new(
        _fs, Mock.Of<IUserInteraction>(), downloader.Object,
        listBuilds: (_, _) => Task.FromResult<IReadOnlyList<GameVersion>>([game]));
    await provider.InstallAsync(_root, game, "windows", Mock.Of<IReporter>(), Token);
  }

  private string[] Recorded() {
    Assert.True(_fs.File.Exists(Full(Record)), $"{Record} was not written.");
    using JsonDocument json = JsonDocument.Parse(_fs.File.ReadAllText(Full(Record)));
    return [.. json.RootElement.GetProperty("files").EnumerateArray().Select(f => f.GetString()!)];
  }

  private async Task<IReadOnlyList<AdoptedContent>> Scan(params PackageAssetState[] installed) {
    using (SdkTestHooks.Use(_fs)) {
      return await new CliAssetHandler(_fs).ScanUnownedAsync(
          new UnownedScanRequest(_root, "server", "win-x64", installed), Token);
    }
  }

  private async Task<string[]> Adopted(params PackageAssetState[] installed) =>
      [.. (await Scan(installed)).Select(a => a.Id)];

  private static string PackId(string uuid) => $"levimc.internal/mcpack/{uuid}";

  private string[] AllFiles() => [.. _fs.Inner.AllFiles.Order(StringComparer.Ordinal)];

  [Fact]
  public async Task Install_RecordsTheFilesItWrote_Atomically() {
    Add("server.properties", "mine");

    await Install(
        ("bedrock_server.exe", "server"), ("server.properties", "theirs"),
        ("behavior_packs/vanilla/manifest.json", Pack(Shipped)), ("../outside", "x"));

    Assert.Equal(
        ["bedrock_server.exe", "behavior_packs/vanilla/manifest.json"],
        Recorded().Order(StringComparer.Ordinal));
    (string from, string to) = Assert.Single(_fs.Moves);
    Assert.EndsWith(Record, to);
    Assert.Equal(to + ".tmp", from);
    Assert.False(_fs.File.Exists(Full(Record + ".tmp")));
  }

  [Fact]
  public async Task Install_Again_ReplacesTheRecord() {
    await Install(("bedrock_server.exe", "server"), ("old.txt", "old"));
    await Install(("bedrock_server.exe", "server"), ("new.txt", "new"));

    Assert.Equal(["bedrock_server.exe", "new.txt"], Recorded().Order(StringComparer.Ordinal));
  }

  [Fact]
  public async Task Scan_AfterInstall_LeavesOutDirectoriesHoldingServerFiles() {
    await Install(
        ("bedrock_server.exe", "server"),
        ("behavior_packs/shipped/manifest.json", Pack(Shipped)),
        ("mods/Shipped/manifest.json", """{ "name": "Shipped" }"""),
        ("worlds/shipped/level.dat", "level"));
    AddGame();
    AddPack("behavior_packs/mine", Mine);
    AddWorld("mine");

    Assert.Equal([PackId(Mine), "levimc.internal/mcworld/mine"], await Adopted());
  }

  [Fact]
  public async Task Scan_WithARecord_TrustsItOverKnownNames() {
    AddGame();
    AddRecord("bedrock_server.exe", "resource_packs/shipped/deep/file.txt");
    AddPack("resource_packs/shipped", Shipped);
    AddPack("behavior_packs/vanilla", Mine);

    Assert.Equal([PackId(Mine)], await Adopted());
  }

  [Fact]
  public async Task Scan_SharedPackId_DoesNotTakeTheServerDirectory() {
    AddGame();
    AddRecord("behavior_packs/shipped/manifest.json");
    AddPack("behavior_packs/shipped", Mine);
    AddPack("resource_packs/mine", Mine);

    AdoptedContent adopted = Assert.Single(await Scan());
    Assert.Equal(["resource_packs/mine/manifest.json"], adopted.Files);
  }

  [Theory]
  [InlineData("windows", "bin-win")]
  [InlineData("", "bin-win")]
  [InlineData("linux", "bin-linux")]
  public async Task Scan_WithoutARecord_RecoversFromTheCachedArchive(string hint, string directory) {
    AddGame(hint);
    Cache(directory, Zip(
        ("bedrock_server.exe", "server"), ("behavior_packs/shipped/manifest.json", Pack(Shipped))));
    AddPack("behavior_packs/shipped", Shipped);
    AddPack("behavior_packs/vanilla", Mine);
    string[] before = AllFiles();

    Assert.Equal([PackId(Mine)], await Adopted());
    // Adopting writes nothing but .lip/local and the state file.
    Assert.Equal(before, AllFiles());
  }

  [Theory]
  [InlineData("github.com/LiteLDev/bds@1.21.0")]
  [InlineData("github.com/liteldEV/BDS")]
  public async Task Scan_WithoutARecord_RecoversFromALegacyServerPackage(string reference) {
    AddLegacyGame(reference, "bedrock_server.exe", "behavior_packs/shipped/manifest.json");
    AddPack("behavior_packs/shipped", Shipped);
    AddPack("behavior_packs/vanilla", Mine);
    string[] before = AllFiles();

    Assert.Equal([PackId(Mine)], await Adopted());
    Assert.Equal(before, AllFiles());
  }

  [Theory]
  [InlineData("behavior_packs/vanilla")]
  [InlineData("behavior_packs/vanilla_1.14")]
  [InlineData("behavior_packs/vanilla_1.26.70")]
  [InlineData("behavior_packs/vanilla_gametest")]
  [InlineData("behavior_packs/test_vanilla_1.11")]
  [InlineData("behavior_packs/chemistry")]
  [InlineData("behavior_packs/chemistry_1.20.50")]
  [InlineData("behavior_packs/editor")]
  [InlineData("behavior_packs/editor-annotations")]
  [InlineData("behavior_packs/experimental_creator_cameras")]
  [InlineData("behavior_packs/experimental_y_2026_drop_4")]
  [InlineData("behavior_packs/offhand_parity")]
  [InlineData("behavior_packs/server_library")]
  [InlineData("behavior_packs/server_ui_library")]
  [InlineData("behavior_packs/server_editor_library")]
  [InlineData("resource_packs/vanilla")]
  [InlineData("resource_packs/vanilla_base")]
  [InlineData("resource_packs/vanilla_1.21.0")]
  [InlineData("resource_packs/chemistry")]
  [InlineData("resource_packs/editor")]
  public async Task Scan_WithoutAnySource_LeavesOutKnownServerPacks(string directory) {
    AddGame();
    AddPack(directory, Shipped);
    AddPack("behavior_packs/my_pack", Mine);
    AddPack("resource_packs/vanilla_tweaks", Other);

    Assert.Equal([PackId(Mine), PackId(Other)], await Adopted());
  }

  [Fact]
  public async Task Scan_WithUnreadableSources_FallsBackToKnownNames() {
    AddGame();
    Add(Record, "{ not json");
    Cache("bin-win", Encoding.UTF8.GetBytes("no zip"));
    AddPack("behavior_packs/vanilla", Shipped);
    AddPack("behavior_packs/mine", Mine);

    Assert.Equal([PackId(Mine)], await Adopted());
  }

  [Fact]
  public async Task Scan_WithoutAGame_AdoptsPacksOfAnyName() {
    AddPack("behavior_packs/vanilla", Shipped);
    Assert.Equal([PackId(Shipped)], await Adopted());

    Add(".lip/state.json", """{ "format": 4, "side": "server", "platform": "win-x64", "packages": [] }""");
    Assert.Equal([PackId(Shipped)], await Adopted());
  }

  [Fact]
  public async Task Adopt_KeepsRecordsAdoptedBefore_AndAdoptsNoMoreServerPacks() {
    AddGame();
    AddPack("behavior_packs/shipped", Shipped);
    LipWorkspace client = TuiHarness.CreateWorkspace(
        _fs, Mock.Of<IUserInteraction>(), null, _root);
    Engine engine = await client.OpenEngineAsync(Token);
    Assert.Equal([PackId(Shipped)], await engine.AdoptAsync(Token));
    string before = _fs.File.ReadAllText(Full(".lip/state.json"));

    AddRecord("behavior_packs/shipped/manifest.json", "behavior_packs/later/manifest.json");
    AddPack("behavior_packs/later", Other);

    Assert.Empty(await engine.AdoptAsync(Token));
    Assert.Equal(before, _fs.File.ReadAllText(Full(".lip/state.json")));
  }

  [Fact]
  public async Task Scan_SkipsOwnedDirectories_IgnoringCase() {
    Add("mods/Owned/manifest.json", """{ "name": "Owned" }""");
    Add("mods/Free/manifest.json", """{ "name": "Free" }""");
    Add("mods/Free/sub/a.txt", "a");
    AddPack("behavior_packs/owned", Shipped);

    IReadOnlyList<AdoptedContent> adopted = await Scan(
        new PackageAssetState("example.com/a", ["MODS/owned/x.dll", "mods/Free", "top.txt"], []),
        new PackageAssetState("example.com/b", ["behavior_packs/owned/a/b.txt"], []));

    AdoptedContent mod = Assert.Single(adopted);
    Assert.Equal("levimc.internal/mcmod/Free", mod.Id);
    Assert.Equal(["mods/Free/manifest.json", "mods/Free/sub/a.txt"], mod.Files);
  }

  [Fact]
  public async Task Scan_GroupsPacksById_InOrder() {
    AddPack("resource_packs/a", Mine);
    AddPack("behavior_packs/b", Other);
    AddPack("behavior_packs/c", Mine);
    AddPack("behavior_packs/d", Mine.ToUpperInvariant());

    IReadOnlyList<AdoptedContent> adopted = await Scan();

    Assert.Equal([PackId(Other), PackId(Mine)], adopted.Select(a => a.Id));
    Assert.Equal("c", adopted[1].Name);
    Assert.Equal(
        ["behavior_packs/c/manifest.json", "behavior_packs/d/manifest.json",
          "resource_packs/a/manifest.json"],
        adopted[1].Files);
  }

  [Fact]
  public async Task Scan_InstalledWorld_IsSkippedWithoutWalkingIt() {
    AddWorld("Bedrock level", "  My World \nsecond line");
    AddWorld("plain");
    AddWorld("fresh", "Fresh");

    IReadOnlyList<AdoptedContent> adopted = await Scan(
        new PackageAssetState("levimc.internal/mcworld/my-world", [], ["mcworld"]),
        new PackageAssetState("levimc.internal/mcworld/plain", [], ["mcworld"]));

    AdoptedContent world = Assert.Single(adopted);
    Assert.Equal("levimc.internal/mcworld/fresh", world.Id);
    Assert.Equal("fresh.mcworld", world.ContentFileName);
    Assert.DoesNotContain(_fs.Walks, w => w.EndsWith("worlds/Bedrock level", StringComparison.Ordinal));
    Assert.DoesNotContain(_fs.Walks, w => w.EndsWith("worlds/plain", StringComparison.Ordinal));
  }

  [Fact]
  public async Task Scan_InstalledPackOrMod_IsSkippedWithoutWalkingIt() {
    AddPack("behavior_packs/p", Mine);
    Add("mods/M/manifest.json", """{ "name": "M" }""");

    Assert.Empty(await Scan(
        new PackageAssetState(PackId(Mine), [], ["mcpack"]),
        new PackageAssetState("levimc.internal/mcmod/M", [], ["mcmod"])));
    Assert.Empty(_fs.Walks);
  }
}
