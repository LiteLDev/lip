using System.IO.Abstractions.TestingHelpers;
using System.Text;
using System.Text.Json;
using Lip.Sdk.Host;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;

namespace Lip.Sdk.Tests.Mcmod;

/// Embedded assets (src instead of urls) delegated to Host.IAssetHandler
/// (protocol/lip.toml.5.scd, "Keys"; protocol/lip-workspace.7.scd, "Installing and uninstalling" step 2).
public class EmbeddedAssetTests {
  private const string Pkg = "example.com/pkg";
  private static readonly OperationOptions _options = new();

  private static string Assets(params (string Type, string Src)[] assets) =>
      "\"assets\": [ " + string.Join(", ", assets.Select(a => $$"""
          { "type": "{{a.Type}}", "src": "{{a.Src}}" }
          """)) + " ]";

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
  public async Task Install_EmbeddedAssetWithHandler_ExtractsAndPassesToAssetHandler(bool directory) {
    // Arrange
    WorkspaceHarness h = new() { AssetHandler = new EchoAssetHandler() };
    h.Restart();
    string argument = AddPackage(h, directory,
        Assets(("mcpack", "content/packs/bp.mcpack"), ("mcmod", "content/mod.zip")),
        new() {
          ["content/packs/bp.mcpack"] = WorkspaceHarness.Zip(new() { ["pack.txt"] = "pack-data" }),
          ["content/mod.zip"] = WorkspaceHarness.Zip(new() { ["mod.dll"] = "mod-data" }),
        });

    // Act
    await h.Service.Install([argument], _options);

    // Assert
    Assert.Equal("pack-data", h.Fs.File.ReadAllText(h.Path("handled/mcpack/pack.txt")));
    Assert.Equal("mod-data", h.Fs.File.ReadAllText(h.Path("handled/mcmod/mod.dll")));
    Assert.False(h.Exists("content/packs/bp.mcpack"));
    LockedPackage package = Assert.Single((await h.Lock()).Packages);
    Assert.Contains("handled/mcpack/pack.txt", package.Files);
    Assert.Contains("handled/mcmod/mod.dll", package.Files);
  }

  [Fact]
  public async Task Install_EmbeddedAssetFromLocalPackageFile_FailsWithoutChanges() {
    // Arrange
    WorkspaceHarness h = new() { AssetHandler = new EchoAssetHandler() };
    h.Restart();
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
    WorkspaceHarness h = new() { AssetHandler = new EchoAssetHandler() };
    h.Restart();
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

  private sealed class EchoAssetHandler : IAssetHandler {
    public bool Handles(string assetType) => assetType is "mcmod" or "mcpack" or "mcaddon" or "mcworld";

    public Task<AssetPlanResult> PlanInstallAsync(
        AssetPlanRequest request, CancellationToken cancellationToken) {
      List<PlannedWrite> writes = [
        .. request.Archive.Files().Select(
            f => new PlannedWrite($"handled/{request.AssetType}/{f}", SourceKey: f, Owned: true)),
      ];
      using JsonDocument state = JsonDocument.Parse($$"""{"hint":"{{request.AssetHint}}"}""");
      return Task.FromResult(new AssetPlanResult(writes, state.RootElement.Clone()));
    }

    public Task<IReadOnlyList<FileWrite>> FinalizeAssetsAsync(
        AssetFinalizeRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FileWrite>>([]);

    public Task<IReadOnlyList<AdoptedContent>> ScanUnownedAsync(
        UnownedScanRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AdoptedContent>>([]);
  }
}
