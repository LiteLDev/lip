using System.Text;
using System.Text.Json;
using Lip.Sdk.Json;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;

namespace Lip.Sdk.Tests.Mcmod;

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
        [new PinnedPackage("github.com/LiteLDev/bds#linux", "1.21.0"),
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
    Lip.Sdk.Mcmod.PackageFile file = PackageFileParser.Parse(Encoding.UTF8.GetBytes(plan.PackageFile));
    PackageEntry entry = Assert.Single(file.Variants[""]);
    Assert.True(entry.Modpack);
    Assert.Equal("1.0.0", file.Version.ToString());
    Assert.Equal(
        ["github.com/LiteLDev/bds#linux", "example.com/dep"],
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
    Lip.Sdk.Mcmod.PackageFile file = PackageFileParser.Parse(Encoding.UTF8.GetBytes(plan.PackageFile));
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
    Assert.Contains("lip setup", ex.Message);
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
        () => ModpackExport.Write(_ws.Fs, _ws.Root, Plan(), _ws.Path("out.zip")));
    Assert.Equal("mine", _ws.Fs.File.ReadAllText(_ws.Path("out.zip")));
  }
}
