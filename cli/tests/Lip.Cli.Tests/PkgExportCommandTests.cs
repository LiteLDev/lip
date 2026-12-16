using System.IO.Compression;
using System.Text;

namespace Lip.Cli.Tests;

/// lip pkg export (prot/lip-pkg.1.scd, "lip pkg export"), run as a user runs it.
public sealed class PkgExportCommandTests(LipProcess lip) : IDisposable, IClassFixture<LipProcess> {
  private readonly string _workspace = Directory.CreateTempSubdirectory("lip-cli-tests-").FullName;
  private readonly LipProcess _lip = lip;

  public void Dispose() {
    Directory.Delete(_workspace, recursive: true);
  }

  private void AddFile(string relative, string content) {
    string path = Path.Join(_workspace, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, content);
  }

  /// A workspace with the game installed by lip and a mod folder that no package installed.
  private void AddWorkspace() {
    AddFile(".lip/state.json", """
        { "format": 4, "side": "server", "platform": "win-x64", "packages": [ {
          "manifest": { "format": 4, "id": "github.com/LiteLDev/bds", "version": "1.21.0",
            "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "", "explicit": true, "ref": "github.com/LiteLDev/bds@1.21.0",
          "files": [ "bedrock_server.exe" ] } ] }
        """);
    AddFile("bedrock_server.exe", "server");
    AddFile("mods/Hand/Hand.dll", "mod");
    AddFile("mods/Hand/config/config.json", "{}");
  }

  [Fact]
  public async Task Export_WithOptions_WritesTheModpack() {
    // Arrange
    AddWorkspace();

    // Act
    (int exitCode, string stdout, string stderr) = await _lip.Run(
        ["pkg", "export", "out.zip", "--id", "example.com/pack", "--version", "2.0.0",
            "--name", "My pack"],
        _workspace);

    // Assert
    Assert.True(exitCode == 0, stderr);
    Assert.Equal("", stdout);
    Assert.Contains("mods/Hand/", stderr);
    using ZipArchive zip = ZipFile.OpenRead(Path.Join(_workspace, "out.zip"));
    Assert.Equal(
        ["config/mcmod/Hand/config/config.json", "files/mods/Hand/Hand.dll", "lip.toml"],
        zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
    using StreamReader reader = new(zip.GetEntry("lip.toml")!.Open(), Encoding.UTF8);
    string toml = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
    Assert.Contains("id = \"example.com/pack\"", toml);
    Assert.Contains("version = \"2.0.0\"", toml);
    Assert.Contains("name = \"My pack\"", toml);
    // The game is written as github.com/LiteLDev/minecraft (prot/lip-package.7.scd,
    // "Dependency kinds").
    Assert.Contains("\"github.com/LiteLDev/minecraft\" = \"1.21.0\"", toml);
  }

  [Fact]
  public async Task Export_DryRun_WritesNothing() {
    // Arrange
    AddWorkspace();
    string[] before = [.. Directory.EnumerateFileSystemEntries(_workspace, "*", SearchOption.AllDirectories)];

    // Act
    (int exitCode, _, string stderr) = await _lip.Run(["pkg", "export", "-n"], _workspace);

    // Assert
    Assert.True(exitCode == 0, stderr);
    Assert.Contains("mods/Hand/config/config.json", stderr);
    Assert.Equal(
        before.Order(StringComparer.Ordinal),
        Directory.EnumerateFileSystemEntries(_workspace, "*", SearchOption.AllDirectories)
            .Where(p => !p.Contains(Path.Join(".lip", "logs"), StringComparison.Ordinal))
            .Order(StringComparer.Ordinal));
  }

  [Fact]
  public async Task Export_WithoutGame_Fails() {
    // Act
    (int exitCode, _, string stderr) = await _lip.Run(["pkg", "export"], _workspace);

    // Assert
    Assert.NotEqual(0, exitCode);
    Assert.Contains("lip setup", stderr);
    Assert.False(Directory.EnumerateFiles(_workspace, "*.mcmodpack").Any());
  }
}
