using System.IO.Abstractions.TestingHelpers;
using System.Text;
using Lip.Core.Mcmod;
using Lip.Core.Mcmod.Install;
using Lip.Core.Mcmod.Lock;

namespace Lip.Core.Tests.Mcmod;

/// Assets of the types "mcmod", "mcpack", "mcaddon" and "mcworld" whose ZIP archive is a file of
/// the archive of the package, named by "src" (protocol/lip.toml.md, "Keys";
/// protocol/lip-workspace.md, "Installing and uninstalling" step 2).
public class EmbeddedAssetTests {
  private const string Pkg = "example.com/pkg";
  private const string Bp = "11111111-1111-1111-1111-111111111111";
  private const string Rp = "22222222-2222-2222-2222-222222222222";

  private static readonly OperationOptions _options = new();

  private static byte[] Pack(string uuid, string type) => WorkspaceHarness.Zip(new() {
    ["manifest.json"] = $$"""
        { "header": { "uuid": "{{uuid}}", "version": [1, 0, 0] }, "modules": [ { "type": "{{type}}" } ] }
        """,
    ["pack_icon.png"] = $"icon of {uuid}",
  });

  private static byte[] World(string? levelName) {
    Dictionary<string, string> files = new() { ["level.dat"] = "level", ["db/CURRENT"] = "db" };
    if (levelName is not null) {
      files["levelname.txt"] = levelName;
    }

    return WorkspaceHarness.Zip(files);
  }

  private static string Assets(params (string Type, string Src)[] assets) =>
      "\"assets\": [ " + string.Join(", ", assets.Select(a => $$"""
          { "type": "{{a.Type}}", "src": "{{a.Src}}" }
          """)) + " ]";

  /// Adds the package as a ZIP file pkg.zip, or as the directory pkg/, holding lip.toml and the
  /// given files; returns the package argument.
  private static string AddPackage(
      WorkspaceHarness h, bool directory, string entry, Dictionary<string, byte[]> files) {
    files["lip.toml"] = Encoding.UTF8.GetBytes(WorkspaceHarness.LipToml(Pkg, "1.0.0", entry));
    if (!directory) {
      h.Fs.AddFile(h.Path("pkg.zip"), new MockFileData(WorkspaceHarness.ZipBytes(files)));
      return "pkg.zip";
    }

    foreach ((string path, byte[] content) in files) {
      h.Fs.AddFile(h.Path("pkg/" + path), new MockFileData(content));
    }

    return "./pkg";
  }

  private static SortedDictionary<string, string> Workspace(WorkspaceHarness h) => new(
      h.Snapshot().Where(e => e.Key.StartsWith(h.Root, StringComparison.Ordinal))
          .ToDictionary(e => e.Key, e => e.Value),
      StringComparer.Ordinal);

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Install_EmbeddedBedrockContent_WritesItAsDownloadedAssetsAre(bool directory) {
    // Arrange
    WorkspaceHarness h = new();
    byte[] addon = WorkspaceHarness.ZipBytes(new() { ["RP.mcpack"] = Pack(Rp, "resources") });
    string argument = AddPackage(h, directory,
        Assets(
            ("mcpack", "content/packs/bp.mcpack"),
            ("mcaddon", "content/addon.mcaddon"),
            ("mcworld", "content/worlds/Survival.mcworld")),
        new() {
          ["content/packs/bp.mcpack"] = Pack(Bp, "data"),
          ["content/addon.mcaddon"] = addon,
          ["content/worlds/Survival.mcworld"] = World(null),
        });

    // Act
    await h.Service.Install([argument], _options);

    // Assert
    Assert.Equal($"icon of {Bp}",
        h.Fs.File.ReadAllText(h.Path($"behavior_packs/{Bp}/pack_icon.png")));
    Assert.True(h.Exists($"resource_packs/{Rp}/manifest.json"));
    // Without levelname.txt the world is named after the file of src.
    Assert.Equal("level", h.Fs.File.ReadAllText(h.Path("worlds/Survival/level.dat")));
    Assert.True(h.Exists("worlds/Survival/world_behavior_packs.json"));
    Assert.False(h.Exists("content/packs/bp.mcpack"));
    LockedPackage package = Assert.Single((await h.Lock()).Packages);
    Assert.Contains($"behavior_packs/{Bp}/manifest.json", package.Files);
    Assert.DoesNotContain(package.Files, f => f.StartsWith("worlds/", StringComparison.Ordinal));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Install_EmbeddedMcmod_WritesTheModDirectory(bool directory) {
    // Arrange
    WorkspaceHarness h = new(withGame: true);
    string argument = AddPackage(h, directory, Assets(("mcmod", "mod.zip")), new() {
      ["mod.zip"] = WorkspaceHarness.Mcmod("Embedded"),
    });

    // Act
    await h.Service.Install([argument], _options);

    // Assert
    Assert.Equal("Embedded binary",
        h.Fs.File.ReadAllText(h.Path("mods/Embedded/Embedded.dll")));
    Assert.True(h.Exists("mods/Embedded/manifest.json"));
  }

  [Fact]
  public async Task Install_EmbeddedAssetFromLocalPackageFile_FailsWithoutChanges() {
    // Arrange
    WorkspaceHarness h = new();
    h.AddFile("a.toml", WorkspaceHarness.LipToml(
        Pkg, "1.0.0", Assets(("mcpack", "content/packs/bp.mcpack"))));
    SortedDictionary<string, string> before = Workspace(h);

    // Act
    Exception ex = await Assert.ThrowsAnyAsync<Exception>(
        () => h.Service.Install(["a.toml"], _options));

    // Assert
    Assert.Contains("ZIP file or a folder", ex.ToString());
    Assert.Equal(before, Workspace(h));
  }

  [Theory]
  [InlineData("content/missing.mcpack", "has no file")]
  [InlineData("content/not-a-zip.mcpack", "is not a ZIP archive")]
  public async Task Install_EmbeddedAssetNotObtained_FailsWithoutChanges(
      string src, string reason) {
    // Arrange
    WorkspaceHarness h = new();
    string argument = AddPackage(h, false, Assets(("mcpack", src)), new() {
      ["content/not-a-zip.mcpack"] = Encoding.UTF8.GetBytes("not a zip"),
    });
    SortedDictionary<string, string> before = Workspace(h);

    // Act
    Exception ex = await Assert.ThrowsAnyAsync<Exception>(
        () => h.Service.Install([argument], _options));

    // Assert
    Assert.Contains(reason, ex.ToString());
    Assert.Equal(before, Workspace(h));
  }

  [Fact]
  public void WorldName_OfSrc_IsItsFileNameWithoutExtension() {
    Assert.Equal("My 50% #1", BedrockContent.WorldName(null, "My 50% #1.mcworld", isUrl: false));
  }
}
