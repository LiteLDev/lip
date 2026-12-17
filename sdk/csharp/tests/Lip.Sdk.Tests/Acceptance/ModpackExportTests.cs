using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Lip.Sdk.Json;
using Lip.Sdk.Modpack;

namespace Lip.Sdk.Tests.Acceptance;

/// lip pkg export names the game of the workspace as github.com/LiteLDev/minecraft, with #linux
/// only for the Linux build of the server, and the patch of the game as the range
/// (prot/lip-pkg.1.scd, "lip pkg export"); and the modpack it writes installs back into a
/// workspace without a game, whose game the host then installs (D3′, D6′).
public sealed class ModpackExportTests : IDisposable {
  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public ModpackExportTests() =>
      _net.ServeServerBuilds(File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));

  public void Dispose() => _net.Dispose();

  private async Task<(string Archive, JsonNode Deps)> Export(AcceptanceWorkspace ws) {
    string archive = await ws.Client.ExportModpack(
        new ModpackOptions(Id: "example.com/pack", Version: "1.0.0"), "pack.zip", dryRun: false);
    using ZipArchive zip = new(ws.Fs.File.OpenRead(archive));
    using StreamReader reader = new(zip.GetEntry("lip.toml")!.Open(), Encoding.UTF8);
    JsonNode document = JsonNode.Parse(
        TomlJson.Parse(await reader.ReadToEndAsync(TestContext.Current.CancellationToken))
            .RootElement.GetRawText())!;
    JsonNode entry = document["variants"]!.AsObject().Single().Value!.AsArray().Single()!;
    return (archive, entry["deps"]!);
  }

  [Theory]
  [InlineData("windows", "github.com/LiteLDev/minecraft")]
  [InlineData("linux", "github.com/LiteLDev/minecraft#linux")]
  public async Task Export_NamesTheGameAsMinecraft(string build, string key) {
    // Arrange
    _ws.AddGame("1.21.0", build);

    // Act
    (_, JsonNode deps) = await Export(_ws);

    // Assert
    Assert.Equal("*", (string?)deps["@modpack"]);
    Assert.Equal("1.21.0-patch.3", (string?)deps[key]);
    Assert.Equal(
        ["@modpack", key],
        deps.AsObject().Select(d => d.Key).Order(StringComparer.Ordinal));
  }

  /// The modpack installs into a workspace without a game: the host installs the game that it
  /// names, of the same build.
  [Theory]
  [InlineData("windows")]
  [InlineData("linux")]
  public async Task Export_ThenInstallWithoutAGame_InstallsTheSameGame(string build) {
    // Arrange
    _ws.AddGame("1.21.0", build);
    (string archive, _) = await Export(_ws);
    AcceptanceWorkspace target = new();
    target.Fs.AddFile(target.Path("pack.zip"), new(_ws.Fs.File.ReadAllBytes(archive)));
    target.Games.ConfirmGame = true;

    // Act
    await target.Client.Install(
        ["./pack.zip"],
        dryRun: false,
        cancellationToken: TestContext.Current.CancellationToken,
        acceptEula: true);

    // Assert
    (string install, bool inTransaction) = Assert.Single(target.Games.Installs);
    Assert.Equal($"1.21.0.03 {build}", install);
    Assert.False(inTransaction);
    Assert.Equal(_ws.Games.Installed, target.Games.Installed);
  }
}
