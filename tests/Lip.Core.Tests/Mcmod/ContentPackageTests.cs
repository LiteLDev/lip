using System.Text;
using Lip.Core.Infrastructure;
using Lip.Core.Mcmod;
using Lip.Core.Mcmod.Editing;
using Lip.Core.Mcmod.Lock;
using Moq;

namespace Lip.Core.Tests.Mcmod;

/// Internal packages and content packages (protocol/lip-package.md, "Internal packages",
/// "Content packages" and "Local paths"; protocol/lip-workspace.md, "Content packages" and
/// "Adoption"), and the names without a path prefix in "deps" (protocol/lip.toml.md, "Keys").
public class ContentPackageTests {
  private const string Bp = "aaaaaaaa-1111-2222-3333-444444444444";
  private const string Rp = "bbbbbbbb-1111-2222-3333-444444444444";
  private static readonly OperationOptions _options = new();

  private readonly WorkspaceHarness _ws = new(withGame: true);

  private static string PackManifest(string uuid, string version = "[1, 0, 0]",
      string type = "data") => $$"""
      { "header": { "uuid": "{{uuid}}", "version": {{version}} }, "modules": [ { "type": "{{type}}" } ] }
      """;

  /// The absolute path of a file outside the workspace.
  private string Outside(string name) => _ws.Fs.Path.Combine(_ws.Root + "-out", name);

  private string AddOutside(string name, byte[] content) {
    string path = Outside(name);
    _ws.Fs.AddFile(path, new(content));
    return path;
  }

  /// The package id and version of the package that a local path names.
  private async Task<(string Id, string Version)> Named(string path) {
    ArchiveHandle archive = await _ws.ArchiveProvider.Open(Ref.FromFile(path));
    PackageDocument document = await new ArchiveReader().Read(archive);
    return (document.Id, document.Version.ToString());
  }

  #region Names

  [Fact]
  public void Parse_DepsKeyWithoutSlash_StandsForLiteLDev() {
    // Arrange
    string toml = WorkspaceHarness.LipToml("example.com/a", "1.0.0", """
        "deps": { "bds": "1.21.0", "LeviLamina#x": "*", "minecraft": "*",
          "example.com/b": "*" }
        """);

    // Act
    PackageFile file = PackageFileParser.Parse(Encoding.UTF8.GetBytes(toml));

    // Assert
    Assert.Equal(
        ["github.com/LiteLDev/bds", "github.com/LiteLDev/LeviLamina#x",
          "github.com/LiteLDev/minecraft", "example.com/b"],
        file.Variants[""][0].Dependencies.Select(d => d.Source.ToString()));
  }

  [Fact]
  public void DependencyKey_BareName_IsValidAndTheSameAsItsFullName() {
    DependencyDraft bare = new() { Package = "bds", Range = "*" };
    DependencyDraft full = new() { Package = "github.com/LiteLDev/bds", Range = "*" };

    Assert.Null(PackageDraftChecks.DependencyKey(bare, [bare]));
    Assert.Equal("github.com/LiteLDev/bds", bare.Id);
    Assert.Equal(DraftProblemKind.DuplicateDependency,
        PackageDraftChecks.DependencyKey(bare, [bare, full])?.Kind);
  }

  [Theory]
  [InlineData("levimc.internal/mcpack/x", "mcpack/x")]
  [InlineData("LEVIMC.INTERNAL/mcmod/A@1.0.0", "mcmod/A@1.0.0")]
  [InlineData("github.com/LiteLDev/bds", "github.com/LiteLDev/bds")]
  [InlineData("levimc.internal", "levimc.internal")]
  public void Display_LeavesOutLevimcInternal(string text, string shown) =>
      Assert.Equal(shown, InternalPackages.Display(text));

  [Fact]
  public void Names_ShownWithoutLevimcInternal() {
    // Arrange
    LockedPackage locked = new() {
      Manifest = System.Text.Json.JsonDocument.Parse(
          """{ "id": "levimc.internal/mcpack/x", "version": "1.0.0" }""").RootElement,
      Variant = "",
      Explicit = true,
      Source = "file:///ws/.lip/local/0",
      Files = [],
    };

    // Act & Assert: protocol/lip.md, "Output".
    Assert.Equal("mcpack/x", PackageArguments.Abbreviate("levimc.internal/mcpack/x"));
    Assert.Equal("LeviLamina", PackageArguments.Abbreviate("github.com/LiteLDev/LeviLamina"));
    Assert.Equal("mcpack/x", PackageDisplay.Name(locked));
    Assert.Equal("mcpack/x",
        new InstalledPackage("levimc.internal/mcpack/x", "1.0.0", true).DisplayName);
  }

  [Theory]
  [InlineData("My World!", "my-world")]
  [InlineData("!!", "content")]
  [InlineData("V1", "v1-")]
  [InlineData("con", "con-")]
  [InlineData("Ünïcode 2", "n-code-2")]
  public void Slug_IsAnElementOfAValidPackageId(string text, string slug) {
    Assert.Equal(slug, InternalPackages.Slug(text));
    Assert.Null(Golang.Org.X.Mod.Module.CheckPath($"levimc.internal/mcworld/{slug}"));
  }

  #endregion

  #region Several mods in a modpack

  [Fact]
  public void Parse_SeveralMcmodAssets_OnlyInTheEntryOfAModpack() {
    string assets = """
        "assets": [ { "type": "mcmod", "src": "a.mcmod" }, { "type": "mcmod", "src": "b.mcmod" } ]
        """;

    Assert.Throws<PackageFormatException>(() => PackageFileParser.Parse(Encoding.UTF8.GetBytes(
        WorkspaceHarness.LipToml("example.com/a", "1.0.0", assets))));
    PackageFile modpack = PackageFileParser.Parse(Encoding.UTF8.GetBytes(WorkspaceHarness.LipToml(
        "example.com/a", "1.0.0", $$""" "deps": { "@modpack": "*", "bds": "*" }, {{assets}}""")));
    Assert.Equal(2, modpack.Variants[""][0].Assets.Count(a => a.Type == AssetType.Mcmod));
  }

  [Fact]
  public async Task Install_PackageWithTwoMcmodAssetsOfOneName_Fails() {
    // Arrange: a pack for the game of the workspace.
    _ws.ServerBuilds = """{ "server/win-x64": ["1.21.0.03"] }""";
    string path = AddOutside("pack.zip", WorkspaceHarness.ZipBytes(new() {
      ["lip.toml"] = Encoding.UTF8.GetBytes(WorkspaceHarness.LipToml("example.com/a", "1.0.0", """
          "deps": { "@modpack": "*", "bds": "1.21.0" },
          "assets": [ { "type": "mcmod", "src": "a.mcmod" }, { "type": "mcmod", "src": "b.mcmod" } ]
          """)),
      ["a.mcmod"] = WorkspaceHarness.Mcmod("Same"),
      ["b.mcmod"] = WorkspaceHarness.Mcmod("Same"),
    }));

    // Act & Assert
    Exception ex = await Assert.ThrowsAnyAsync<Exception>(
        () => _ws.Service.Install([path], _options with { AcceptEula = true }));
    Assert.Contains("same mod name", ex.ToString());
    Assert.False(_ws.Exists("mods/Same/Same.dll"));
  }

  #endregion

  #region Local paths

  [Fact]
  public async Task Open_FolderWithPackageFile_IsTheLeviMCPackage() {
    _ws.Fs.AddFile(Outside("pkg/lip.toml"),
        new(WorkspaceHarness.LipToml("example.com/pkg", "1.0.0")));
    _ws.Fs.AddFile(Outside("pkg/manifest.json"), new("""{ "name": "Mod" }"""));

    Assert.Equal(("example.com/pkg", "1.0.0"), await Named(Outside("pkg")));
  }

  [Fact]
  public async Task Open_FolderWithModManifestAndWorld_IsTheMod() {
    _ws.Fs.AddFile(Outside("Folder/manifest.json"),
        new("""{ "name": "My.Mod", "version": [1, 2, 3] }"""));
    _ws.Fs.AddFile(Outside("Folder/level.dat"), new("level"));

    Assert.Equal(("levimc.internal/mcmod/My.Mod", "1.2.3"), await Named(Outside("Folder")));
  }

  [Fact]
  public async Task Open_ZipWithWorldAndPack_IsTheWorldOfItsLevelName() {
    string path = AddOutside("Some.zip", WorkspaceHarness.Zip(new() {
      ["w/level.dat"] = "level",
      ["w/levelname.txt"] = " The Castle \nsecond line",
      ["manifest.json"] = PackManifest(Bp),
    }));

    Assert.Equal(("levimc.internal/mcworld/the-castle", "0.0.0"), await Named(path));
  }

  [Fact]
  public async Task Open_ZipWithRootPack_IsThePack() {
    string path = AddOutside("p.zip", WorkspaceHarness.Zip(new() {
      ["manifest.json"] = PackManifest(Bp.ToUpperInvariant(), "\"2.0.0-beta.1\""),
      ["sub/manifest.json"] = PackManifest(Rp),
      ["other/manifest.json"] = PackManifest("cccccccc-1111-2222-3333-444444444444"),
    }));

    Assert.Equal(($"levimc.internal/mcpack/{Bp}", "2.0.0-beta.1"), await Named(path));
  }

  [Fact]
  public async Task Open_ZipWithTwoPacks_IsTheAddonOfItsName() {
    string path = AddOutside("Cool Add-On.zip", WorkspaceHarness.Zip(new() {
      ["BP/manifest.json"] = PackManifest(Bp, "[1, 0, 0]"),
      ["RP/manifest.json"] = PackManifest(Rp, "[1, 10, 0]", "resources"),
    }));

    Assert.Equal(("levimc.internal/mcaddon/cool-add-on", "1.10.0"), await Named(path));
  }

  [Fact]
  public async Task Open_ZipWithOneMcpackFile_IsAnAddon() {
    string path = AddOutside("one.zip", WorkspaceHarness.ZipBytes(new() {
      ["x.mcpack"] = WorkspaceHarness.Zip(new() { ["manifest.json"] = PackManifest(Bp) }),
    }));

    Assert.Equal(("levimc.internal/mcaddon/one", "1.0.0"), await Named(path));
  }

  [Fact]
  public async Task Open_ZipWithOnePackInAFolder_IsThePack() {
    string path = AddOutside("one.zip", WorkspaceHarness.Zip(new() {
      ["Pack/manifest.json"] = PackManifest(Bp),
    }));

    Assert.Equal(($"levimc.internal/mcpack/{Bp}", "1.0.0"), await Named(path));
  }

  [Fact]
  public async Task Open_Mcmod_IsThePackageWhenItHasOneAndTheModOtherwise() {
    string package = AddOutside("p.mcmod", WorkspaceHarness.Zip(new() {
      ["lip.toml"] = WorkspaceHarness.LipToml("example.com/p", "3.0.0"),
      ["manifest.json"] = """{ "name": "P" }""",
    }));
    string mod = AddOutside("m.mcmod", WorkspaceHarness.Mcmod("M", "\"version\": \"0.5.0\""));
    string world = AddOutside("w.mcmod", WorkspaceHarness.Zip(new() { ["level.dat"] = "l" }));

    Assert.Equal(("example.com/p", "3.0.0"), await Named(package));
    Assert.Equal(("levimc.internal/mcmod/M", "0.5.0"), await Named(mod));
    ArchiveUnavailableException ex = await Assert.ThrowsAsync<ArchiveUnavailableException>(
        () => Named(world));
    Assert.Contains("not a mod", ex.Message);
  }

  [Fact]
  public async Task Open_McpackWithPackageFile_IsStillThePack() {
    string path = AddOutside("x.mcpack", WorkspaceHarness.Zip(new() {
      ["lip.toml"] = WorkspaceHarness.LipToml("example.com/p", "3.0.0"),
      ["manifest.json"] = PackManifest(Bp, "\"not a version\""),
    }));

    Assert.Equal(($"levimc.internal/mcpack/{Bp}", "0.0.0"), await Named(path));
  }

  [Fact]
  public async Task Open_ZipOfNoContent_IsNoPackage() {
    string path = AddOutside("x.zip", WorkspaceHarness.Zip(new() {
      ["readme.txt"] = "hello",
      ["inner/lip.toml"] = "",
    }));

    ArchiveUnavailableException ex = await Assert.ThrowsAsync<ArchiveUnavailableException>(
        () => Named(path));
    Assert.Contains("not a lip package", ex.Message);
    Assert.Contains("inner/lip.toml", ex.Message);
  }

  [Fact]
  public async Task Open_ModWhoseNameIsNoElement_IsNoContent() {
    string path = AddOutside("x.zip", WorkspaceHarness.Zip(new() {
      ["manifest.json"] = """{ "name": "con" }""",
    }));

    await Assert.ThrowsAsync<ArchiveUnavailableException>(() => Named(path));
  }

  [Fact]
  public async Task Open_SameContentTwice_IsTheSameArchive() {
    string a = AddOutside("a/x.mcpack", WorkspaceHarness.Zip(new() { ["manifest.json"] = PackManifest(Bp) }));
    string b = AddOutside("b/x.mcpack", _ws.Fs.File.ReadAllBytes(a));

    ArchiveHandle first = await _ws.ArchiveProvider.Open(Ref.FromFile(a));
    ArchiveHandle second = await _ws.ArchiveProvider.Open(Ref.FromFile(b));

    Assert.Equal(first.Content, second.Content);
  }

  #endregion

  #region Installing

  [Fact]
  public async Task Install_PackAgain_UpgradesRatherThanDuplicates() {
    // Arrange
    string v1 = AddOutside("v1/Pack.mcpack",
        WorkspaceHarness.Zip(new() { ["manifest.json"] = PackManifest(Bp, "[1, 0, 0]") }));
    string v2 = AddOutside("v2/Renamed.mcpack", WorkspaceHarness.Zip(new() {
      ["manifest.json"] = PackManifest(Bp, "[2, 0, 0]"),
      ["new.txt"] = "new",
    }));
    LocalContentStore store = new(_ws.Fs);

    // Act
    await _ws.Service.Install([v1], _options);
    string firstSource = (await _ws.Lock()).Packages.Single(p => p.Id.EndsWith(Bp)).Source;
    await _ws.Service.Install([v2], _options);
    OperationResult again = await _ws.Service.Install([v2], _options);

    // Assert
    LockedPackage pack = Assert.Single((await _ws.Lock()).Packages, p => p.Id.EndsWith(Bp));
    Assert.Equal(($"levimc.internal/mcpack/{Bp}", "2.0.0", true),
        (pack.Id, pack.Version, pack.Explicit));
    Assert.False(again.Changes);
    Assert.True(store.Holds(_ws.Root, Ref.Parse(pack.Source, allowFile: true)));
    Assert.NotEqual(firstSource, pack.Source);
    Assert.Equal([_ws.Fs.Path.GetFileName(Ref.Parse(pack.Source, allowFile: true).LocalPath)],
        _ws.Fs.Directory.GetFiles(store.Directory(_ws.Root)).Select(_ws.Fs.Path.GetFileName));
    Assert.True(_ws.Exists($"behavior_packs/{Bp}/new.txt"));

    // The file it was installed from is not needed any more.
    _ws.Fs.Directory.Delete(_ws.Root + "-out", recursive: true);
    await _ws.Service.Update([], _options);
    await _ws.Service.Uninstall([$"mcpack/{Bp}"], _options);
    Assert.False(_ws.Exists($"behavior_packs/{Bp}/manifest.json"));
    Assert.False(_ws.Fs.Directory.Exists(store.Directory(_ws.Root)));
  }

  [Fact]
  public async Task Install_DependencyOnContentPackage_NeverReadsTheNetwork() {
    // Arrange
    string app = AddOutside("app.zip", WorkspaceHarness.Zip(new() {
      ["lip.toml"] = WorkspaceHarness.LipToml("example.com/app", "1.0.0",
          $$""" "deps": { "levimc.internal/mcpack/{{Bp}}": ">=1.0.0" }"""),
    }));

    // Act & Assert: without the pack installed, there is no candidate.
    Exception ex = await Assert.ThrowsAnyAsync<Exception>(
        () => _ws.Service.Install([app], _options));
    Assert.Contains($"mcpack/{Bp}", ex.ToString());
    Assert.Empty(_ws.Git.ListedRefs);
    _ws.Downloader.Verify(d => d.DownloadFile(
        It.IsAny<Flurl.Url>(), It.IsAny<System.IO.Abstractions.IFileInfo>(),
        It.IsAny<Action<Flurl.Url>?>()), Times.Never);

    // With it installed, the installed package satisfies the dependency.
    await _ws.Service.Install(
        [AddOutside("p.mcpack", WorkspaceHarness.Zip(new() { ["manifest.json"] = PackManifest(Bp) }))],
        _options);
    await _ws.Service.Install([app], _options);
    Assert.Empty(_ws.Git.ListedRefs);
    Assert.Equal(2, (await _ws.Lock()).Packages.Count(p => p.Explicit && p.Id != BedrockServer.Repository));
    Assert.Empty(await _ws.Service.PackageVersions($"levimc.internal/mcpack/{Rp}"));
    Assert.Equal(["1.0.0"],
        (await _ws.Service.PackageVersions($"levimc.internal/mcpack/{Bp}")).Select(v => v.ToString()));
    Assert.Empty(await _ws.Service.PackageVersions(GameDependency.ClientGame));
    Assert.Empty(_ws.Git.ListedRefs);
  }

  #endregion

  #region Adoption

  [Fact]
  public async Task Operation_AdoptsUnownedContentOnce() {
    // Arrange: a mod folder, a pack in both pack directories, a world, and what is not content.
    _ws.AddFile("mods/Hand/manifest.json", """{ "name": "Hand", "version": "1.0.0" }""");
    _ws.AddFile("mods/Hand/Hand.dll", "hand");
    _ws.AddFile("mods/NotAMod/readme.txt", "x");
    _ws.AddFile("behavior_packs/mine/manifest.json", PackManifest(Bp));
    _ws.AddFile("resource_packs/mine_rp/manifest.json", PackManifest(Bp));
    _ws.AddFile("resource_packs/broken/manifest.json", "{}");
    _ws.AddFile("worlds/Bedrock level/level.dat", "level");
    _ws.AddFile("worlds/Bedrock level/levelname.txt", "Bedrock level");
    SortedDictionary<string, string> before = _ws.Snapshot();

    // Act: a dry run adopts nothing; an operation adopts, and the next one nothing more.
    await _ws.Service.Update([], _options with { DryRun = true });
    SortedDictionary<string, string> afterDryRun = _ws.Snapshot();
    await _ws.Service.Update([], _options);
    LockFile first = await _ws.Lock();
    await _ws.Service.Update([], _options);
    LockFile second = await _ws.Lock();

    // Assert
    Assert.Equal(before, afterDryRun);
    Dictionary<string, LockedPackage> adopted = second.Packages
        .Where(p => InternalPackages.IsContent(p.Id)).ToDictionary(p => p.Id);
    Assert.Equal(
        ["levimc.internal/mcmod/Hand", $"levimc.internal/mcpack/{Bp}",
          "levimc.internal/mcworld/bedrock-level"],
        adopted.Keys);
    Assert.All(adopted.Values, p => Assert.True(p.Explicit));
    Assert.Equal(["mods/Hand/Hand.dll", "mods/Hand/manifest.json"],
        adopted["levimc.internal/mcmod/Hand"].Files);
    Assert.Equal(["behavior_packs/mine/manifest.json", "resource_packs/mine_rp/manifest.json"],
        adopted[$"levimc.internal/mcpack/{Bp}"].Files);
    Assert.Empty(adopted["levimc.internal/mcworld/bedrock-level"].Files);
    Assert.Equal(
        first.Packages.Select(p => (p.Identity, p.Source)),
        second.Packages.Select(p => (p.Identity, p.Source)));
    Assert.Equal(3, _ws.Fs.Directory.GetFiles(new LocalContentStore(_ws.Fs).Directory(_ws.Root)).Length);
    Assert.Equal("hand", _ws.Fs.File.ReadAllText(_ws.Path("mods/Hand/Hand.dll")));

    // Uninstalling an adopted mod deletes its files; an adopted world stays.
    await _ws.Service.Uninstall(["mcmod/Hand", "mcworld/bedrock-level"], _options);
    Assert.False(_ws.Exists("mods/Hand/Hand.dll"));
    Assert.True(_ws.Exists("worlds/Bedrock level/level.dat"));
  }

  #endregion
}
