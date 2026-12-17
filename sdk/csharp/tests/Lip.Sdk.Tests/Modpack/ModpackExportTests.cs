using System.Text;
using System.Text.Json;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Modpack;
using Lip.Sdk.PackageFile;
using Lip.Sdk.Tests.Mcmod;
using ModpackPlan = Lip.Sdk.Modpack.InternalModpackPlan;
using PackageFileDocument = Lip.Sdk.Mcmod.PackageFileDocument;

namespace Lip.Sdk.Tests.Modpack;

/// What lip pkg export shares, and its package file (prot/lip-pkg.1.scd, "lip pkg export").
public class ModpackExportTests {
  private const string Bp = "11111111-1111-1111-1111-111111111111";

  private readonly WorkspaceHarness _ws = new();

  /// A state file with the game, a mod that a remote repository installed, and a package from a
  /// local path that needs a dependency package.
  private void AddState() => _ws.AddFile(".lip/state.json", """
      { "format": 4, "side": "server", "platform": "win-x64", "packages": [
        { "manifest": { "format": 4, "id": "github.com/LiteLDev/bds", "version": "1.21.0",
            "variants": { "linux": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "linux", "explicit": true, "ref": "github.com/LiteLDev/bds#linux@1.21.0",
          "files": [ "bedrock_server", "behavior_packs/vanilla/manifest.json" ] },
        { "manifest": { "format": 4, "id": "example.com/dep", "version": "2.0.0+build.1",
            "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "", "explicit": false, "ref": "example.com/dep",
          "files": [ "mods/Dep/Dep.dll" ] },
        { "manifest": { "format": 4, "id": "example.com/unneeded", "version": "1.0.0",
            "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "", "explicit": false, "ref": "example.com/unneeded", "files": [] },
        { "manifest": { "format": 4, "id": "example.com/local", "version": "0.1.0",
            "variants": { "": [ { "side": "server", "platform": "win-x64",
              "deps": { "example.com/dep": "^2.0.0" } } ] } },
          "variant": "", "explicit": true, "ref": "file:///src/local",
          "files": [ "plugins/a.txt", "plugins/gone.txt", "mods/Dep/config/c.json" ] } ] }
      """);

  private ModpackPlan Plan(ModpackOptions? options = null) {
    using JsonDocument state = JsonDocument.Parse(_ws.Fs.File.ReadAllText(_ws.LockPath));
    LockFile? lockFile = _ws.Fs.File.Exists(_ws.LockPath)
        ? JsonSerializer.Deserialize<LockFile>(state.RootElement.GetRawText())
        : null;
    return ModpackExport.Plan(_ws.Fs, _ws.Root, lockFile, options ?? new ModpackOptions());
  }

  private static JsonElement Entry(ModpackPlan plan) {
    using JsonDocument document = TomlJson.Parse(plan.PackageFile);
    return document.RootElement.GetProperty("variants").GetProperty("")[0].Clone();
  }

  [Fact]
  public void DefaultFileName_IsLastSegmentAndVersion_WithTheModpackExtension() {
    // Arrange
    ModpackPlan plan = new(
        "modpack.local/my-server", "1.2.0", [], [], [], [], [], [], "");

    // Act & Assert: prot/lip-pkg.1.scd, "lip pkg export".
    Assert.Equal("my-server-1.2.0.mcmodpack", plan.DefaultFileName);
  }

  [Fact]
  public void Plan_Workspace_SharesWhatNoRemotePackageInstalled() {
    // Arrange
    AddState();
    _ws.AddFile("bedrock_server", "server");
    _ws.AddFile("behavior_packs/vanilla/manifest.json",
        $$"""{ "header": { "uuid": "{{Bp.Replace('1', '9')}}", "version": [1, 0, 0] } }""");
    _ws.AddFile("behavior_packs/mine/manifest.json",
        $$"""{ "header": { "uuid": "{{Bp}}", "version": [1, 0, 0] } }""");
    _ws.AddFile("resource_packs/mine/manifest.json",
        $$"""{ "header": { "uuid": "{{Bp}}", "version": [1, 0, 0] } }""");
    _ws.AddFile("resource_packs/broken/manifest.json", "{}");
    _ws.AddFile("worlds/A [1]/level.dat", "a");
    _ws.AddFile("worlds/A [1]/db/x", "x");
    _ws.AddFile("worlds/notaworld/x", "x");
    _ws.AddFile("mods/Dep/Dep.dll", "dep");
    _ws.AddFile("mods/Dep/config/c.json", "{}");
    _ws.AddFile("mods/Dep/config/notes.txt", "not a configuration file");
    _ws.AddFile("mods/Dep/config.toml", "a = 1");
    _ws.AddFile("mods/Hand/Hand.dll", "hand");
    _ws.AddFile("mods/Hand/config/sub/h.json", "{}");
    _ws.AddFile("plugins/a.txt", "a");
    _ws.AddFile("plugins/unowned.txt", "u");

    // Act
    ModpackPlan plan = Plan(new ModpackOptions(Name: "Pack"));

    // Assert
    Assert.Equal(
        [new PinnedPackage("github.com/LiteLDev/minecraft#linux", "1.21.0"),
            new PinnedPackage("example.com/dep", "2.0.0")],
        plan.Pinned);
    Assert.Equal([("behavior_packs/mine", $"content/mcpack/{Bp}.mcpack")],
        plan.Packs.Select(p => (p.Path, p.ArchivePath)));
    ExportedDirectory world = Assert.Single(plan.Worlds);
    Assert.Equal("content/mcworld/A _1].mcworld", world.ArchivePath);
    Assert.Equal(["db/x", "level.dat"], world.Files);
    Assert.Equal(["mods/Hand"], plan.BundledModDirectories);
    Assert.Equal(["mods/Hand/Hand.dll", "plugins/a.txt"], plan.Files.Select(f => f.Path));
    Assert.Equal("files/plugins/a.txt", plan.Files[1].ArchivePath);
    Assert.Equal(
        ["mods/Dep/config.toml", "mods/Dep/config/c.json", "mods/Hand/config/sub/h.json"],
        plan.Configs.Select(f => f.Path));
    Assert.Equal("config/mcmod/Dep/config.toml", plan.Configs[0].ArchivePath);

    // The package file, as lip reads it.
    PackageFileDocument file = PackageFileParser.Parse(Encoding.UTF8.GetBytes(plan.PackageFile));
    PackageEntry entry = Assert.Single(file.Variants[""]);
    Assert.True(entry.Modpack);
    Assert.Equal("1.0.0", file.Version.ToString());
    Assert.Equal(
        ["github.com/LiteLDev/minecraft#linux", "example.com/dep"],
        entry.Dependencies.Select(d => d.Source.ToString()));
    Assert.Equal(
        [(AssetType.Mcpack, $"content/mcpack/{Bp}.mcpack"),
            (AssetType.Mcworld, "content/mcworld/A _1].mcworld"), (AssetType.Self, null)],
        entry.Assets.Select(a => (a.Type, a.Src)));
    Assert.Equal(
        [new EntryPlacement("files/", ""), new EntryPlacement("config/mcmod/", "mods/")],
        entry.Assets[2].Placements);
    Assert.Equal(3, entry.PreserveFiles.Count);
    Assert.Equal("Pack", file.Json.GetProperty("info").GetProperty("name").GetString());
  }

  [Fact]
  public void Plan_NoWorldsAndNothingBundled_HasOnlyDependencies() {
    // Arrange
    AddState();
    _ws.AddFile("worlds/A/level.dat", "a");

    // Act
    ModpackPlan plan = Plan(new ModpackOptions(NoWorlds: true));

    // Assert
    Assert.Empty(plan.Worlds);
    JsonElement entry = Entry(plan);
    Assert.False(entry.TryGetProperty("assets", out _));
    Assert.False(entry.TryGetProperty("preserve", out _));
    Assert.Equal("*", entry.GetProperty("deps").GetProperty("@modpack").GetString());
  }

  [Fact]
  public void Plan_PathsWithTemplatesAndGlobCharacters_ReadBackAsThemselves() {
    // Arrange
    AddState();
    _ws.AddFile("mods/{{x}}/config/a[*?].json", "{}");

    // Act
    ModpackPlan plan = Plan(new ModpackOptions(Name: "{{ id }}"));

    // Assert
    PackageFileDocument file = PackageFileParser.Parse(Encoding.UTF8.GetBytes(plan.PackageFile));
    Assert.Equal("{{ id }}", file.Json.GetProperty("info").GetProperty("name").GetString());
    PathGlob glob = Assert.Single(file.Variants[""][0].PreserveFiles);
    Assert.True(glob.IsMatch("mods/{{x}}/config/a[*?].json"));
    Assert.False(glob.IsMatch("mods/{{x}}/config/a[b].json"));
    Assert.Equal(["mods/{{x}}"], plan.BundledModDirectories);
  }

  [Theory]
  [InlineData("My Server (1)", "modpack.local/my-server-1")]
  [InlineData("服务器", "modpack.local/modpack")]
  [InlineData("-a--b-", "modpack.local/a-b")]
  public void DefaultId_IsAPackageId(string directory, string id) {
    Assert.Equal(id, ModpackExport.DefaultId(directory));
    Assert.Null(Golang.Module.CheckPath(id));
  }

  [Fact]
  public void Plan_WithoutGame_Throws() {
    InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
        () => ModpackExport.Plan(_ws.Fs, _ws.Root, null, new ModpackOptions()));
    Assert.Contains("no recorded game", ex.Message);
  }

  [Fact]
  public void Plan_InterruptedOperation_Throws() {
    AddState();
    _ws.AddFile(".lip/journal", "");

    Assert.Throws<InvalidOperationException>(() => Plan());
  }

  [Theory]
  [InlineData("not a module", null)]
  [InlineData(null, "1.0")]
  public void Plan_InvalidOptions_Throw(string? id, string? version) {
    AddState();

    Assert.Throws<FormatException>(() => Plan(new ModpackOptions(id, version)));
  }

  [Fact]
  public void Plan_TwoWorldsOfOneFileName_Throws() {
    AddState();
    _ws.AddFile("worlds/a*/level.dat", "a");
    _ws.AddFile("worlds/a?/level.dat", "a");

    Assert.Throws<InvalidOperationException>(() => Plan());
  }

  [Fact]
  public async Task Write_ExistingFile_FailsAndKeepsIt() {
    AddState();
    _ws.AddFile("out.zip", "mine");

    await Assert.ThrowsAsync<InvalidOperationException>(
        () => ModpackExport.WriteAsync(
            _ws.Fs, _ws.Root, Plan(), _ws.Path("out.zip"), TestContext.Current.CancellationToken));
    Assert.Equal("mine", _ws.Fs.File.ReadAllText(_ws.Path("out.zip")));
  }

  /// A workspace with a mod and its configuration, a pack, a world and a file of a local
  /// package, all of which an export can leave out.
  private ModpackPlan PlanWithItems() {
    AddState();
    _ws.AddFile("mods/Own/manifest.json", """{ "name": "Own" }""");
    _ws.AddFile("mods/Own/Own.dll", "own");
    _ws.AddFile("mods/Own/config/o.json", "{}");
    _ws.AddFile("behavior_packs/mine/manifest.json",
        $$"""{ "header": { "uuid": "{{Bp}}", "version": [1, 0, 0] } }""");
    _ws.AddFile("worlds/W/level.dat", "level");
    _ws.AddFile("plugins/a.txt", "a");
    return Plan();
  }

  [Fact]
  public void Plan_Items_NameWhatCanBeLeftOut() {
    ModpackPlan plan = PlanWithItems();

    Assert.Equal("1.21.0", plan.Game);
    Assert.Equal(
        [
          ("mod:mods/Own", ModpackItemKind.Mod, "Own", (string?)null),
          ("behaviorPack:behavior_packs/mine", ModpackItemKind.BehaviorPack, "mine", null),
          ("world:worlds/W", ModpackItemKind.World, "W", null),
          ("config:mods/Own/config/o.json", ModpackItemKind.Config, "mods/Own/config/o.json",
            "mod:mods/Own"),
          ("file:plugins/a.txt", ModpackItemKind.File, "plugins/a.txt", null),
        ],
        plan.Items.Select(i => (i.Id, i.Kind, i.Name, i.Owner)));
    Assert.Equal(5, plan.Items.Single(i => i.Kind == ModpackItemKind.World).Size);
  }

  [Fact]
  public void Manifest_Excluded_LeavesOutTheItemsAndWhatTheyOwn() {
    ModpackPlan plan = PlanWithItems();

    string manifest = ModpackExport.Manifest(
        plan, new HashSet<string> { "mod:mods/Own", "world:worlds/W" },
        new ModpackOptions(Id: "example.com/chosen", Version: "3.0.0", Name: "Chosen"));

    PackageFileDocument file = PackageFileParser.Parse(Encoding.UTF8.GetBytes(manifest));
    Assert.Equal("example.com/chosen", file.Id);
    Assert.Equal("3.0.0", file.Version.ToString());
    PackageEntry entry = Assert.Single(file.Variants[""]);
    Assert.Equal(
        ["github.com/LiteLDev/minecraft#linux", "example.com/dep"],
        entry.Dependencies.Select(d => d.Source.ToString()));
    Assert.Equal(
        [(AssetType.Mcpack, $"content/mcpack/{Bp}.mcpack")],
        entry.Assets.Where(a => a.Type != AssetType.Self).Select(a => (a.Type, a.Src)));
    Assert.DoesNotContain("o.json", manifest, StringComparison.Ordinal);
    Assert.Throws<FormatException>(() => ModpackExport.Manifest(
        plan, new HashSet<string>(), new ModpackOptions(Version: "one")));
  }

  [Fact]
  public async Task WriteAsync_ToAStream_WritesTheChosenItems() {
    ModpackPlan plan = PlanWithItems();
    using MemoryStream output = new();

    await ModpackExport.WriteAsync(
        _ws.Fs, _ws.Root, plan, new HashSet<string> { "file:plugins/a.txt" },
        new ModpackOptions(), output, TestContext.Current.CancellationToken);

    output.Position = 0;
    using System.IO.Compression.ZipArchive zip = new(output);
    List<string> entries = [.. zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal)];
    Assert.Contains("lip.toml", entries);
    Assert.Contains("content/mcmod/Own.mcmod", entries);
    Assert.Contains("content/mcworld/W.mcworld", entries);
    Assert.Contains("config/mcmod/Own/config/o.json", entries);
    Assert.DoesNotContain("files/plugins/a.txt", entries);
  }

  [Fact]
  public async Task Plan_ClientInstance_ExportsAClientEntryWithTheWorldsOfTheGameData() {
    // Arrange: a client instance, its packages read for the client, and worlds both in the
    // instance and in the game data.
    _ws.AddFile(".lip/state.json", """
        { "format": 4, "side": "client", "platform": "win-x64", "packages": [
          { "manifest": { "format": 4, "id": "example.com/dep", "version": "2.0.0",
              "variants": { "": [ { "side": "client", "platform": "win-x64" } ] } },
            "variant": "", "explicit": true, "ref": "example.com/dep", "files": [] } ] }
        """);
    _ws.AddFile("worlds/Here/level.dat", "here");
    string gameData = _ws.Fs.Path.Join(_ws.Fs.Path.GetTempPath(), "game-data", "worlds");
    _ws.Fs.AddFile(_ws.Fs.Path.Join(gameData, "Played", "level.dat"), new("played"));
    _ws.Fs.AddFile(_ws.Fs.Path.Join(gameData, "Played", "db", "x"), new("x"));

    // Act
    ModpackPlan plan = Plan(new ModpackOptions(
        GameBuildHint: "", Game: "1.21.130", WorldsDirectory: gameData));

    // Assert
    Assert.Equal("client", plan.Side);
    Assert.Equal(
        [new PinnedPackage("github.com/LiteLDev/minecraft", "1.21.130"),
            new PinnedPackage("example.com/dep", "2.0.0")],
        plan.Pinned);
    JsonElement entry = Entry(plan);
    Assert.Equal("client", entry.GetProperty("side").GetString());
    Assert.Equal(
        "1.21.130", entry.GetProperty("deps").GetProperty("github.com/LiteLDev/minecraft").GetString());
    ExportedDirectory world = Assert.Single(plan.Worlds);
    Assert.Equal("worlds/Played", world.Path);
    Assert.Equal(["db/x", "level.dat"], world.Files);
    Assert.Equal(7, plan.Items.Single(i => i.Kind == ModpackItemKind.World).Size);

    using MemoryStream output = new();
    await ModpackExport.WriteAsync(
        _ws.Fs, _ws.Root, plan, new HashSet<string>(), new ModpackOptions(), output,
        TestContext.Current.CancellationToken);
    output.Position = 0;
    using System.IO.Compression.ZipArchive zip = new(output);
    Assert.Contains("content/mcworld/Played.mcworld", zip.Entries.Select(e => e.FullName));
  }

  [Fact]
  public void Plan_ServerHint_DependsOnTheBuildOfTheGame() {
    AddState();

    ModpackPlan plan = Plan(new ModpackOptions(GameBuildHint: "windows"));

    Assert.Equal("server", plan.Side);
    Assert.Equal("github.com/LiteLDev/minecraft", plan.Pinned[0].Identity);
    Assert.Equal("server", Entry(plan).GetProperty("side").GetString());
  }

  [Theory]
  [InlineData("android")]
  [InlineData("Linux")]
  public void Plan_InvalidHint_Throws(string hint) {
    AddState();

    Assert.Throws<FormatException>(() => Plan(new ModpackOptions(GameBuildHint: hint)));
  }

  [Fact]
  public void Plan_NoGame_Throws() {
    _ws.AddFile(".lip/state.json", """
        { "format": 4, "side": "client", "platform": "win-x64", "packages": [] }
        """);

    Assert.Throws<InvalidOperationException>(() => Plan(new ModpackOptions(GameBuildHint: "")));
  }

  [Fact]
  public void Plan_NoHint_ClientWorkspace_Throws() {
    // lip pkg export exports only a server workspace (prot/lip-pkg.1.scd).
    _ws.AddFile(".lip/state.json", """
        { "format": 4, "side": "client", "platform": "win-x64", "packages": [] }
        """);

    Assert.Throws<InvalidOperationException>(
        () => Plan(new ModpackOptions(Game: "1.21.130")));
  }
}
