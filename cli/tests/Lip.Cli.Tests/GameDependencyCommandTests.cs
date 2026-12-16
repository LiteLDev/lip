using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Lip.Cli.Tests;

/// The game as a dependency, run as a user runs lip (D3′ and D6′ of the SDK alignment;
/// prot/lip-package.7.scd, "Dependency kinds"): github.com/LiteLDev/minecraft[#build], short
/// minecraft, is the canonical name of the game of the workspace, and github.com/LiteLDev/bds,
/// short bds, its legacy alias. lip reads both and writes minecraft. lip uninstall never removes
/// the game. Neither repository is ever read: the commands here need no network, which is closed
/// to them.
public sealed partial class GameDependencyCommandTests(LipProcess lip)
    : IDisposable, IClassFixture<LipProcess> {
  private const string PendingU16 =
      "pending #538 and #550: lip accepts the game as github.com/LiteLDev/minecraft[#build]"
      + " (D3′); on main lip rejects minecraft as the client game";

  private const string PendingU4 =
      "pending #550 and #544: a dependency on the game is satisfied by the game that the host"
      + " reports (D3′, D6′); on main lip reads the builds list of the server for it";

  private const string PendingExport =
      "pending #547: lip pkg export writes the game as minecraft[#build] (D3′); on main it"
      + " writes bds";

  private const string PendingMigrate =
      "pending #545: lip pkg migrate writes the game as minecraft[#build] (D3′); on main it"
      + " writes bds";

  private const string PendingUninstall =
      "pending #550 and #538: lip uninstall never removes the game (D6′); on main the game is"
      + " a package of github.com/LiteLDev/bds that it removes";

  private readonly string _workspace = Directory.CreateTempSubdirectory("lip-cli-tests-").FullName;
  private readonly string _home = Directory.CreateTempSubdirectory("lip-cli-home-").FullName;
  private readonly LipProcess _lip = lip;

  public void Dispose() {
    Directory.Delete(_workspace, recursive: true);
    Directory.Delete(_home, recursive: true);
  }

  private void AddFile(string relative, string content) {
    string path = Path.Join(_workspace, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, content);
  }

  /// The environment of lip: user directories of its own (prot/lip-userspace.7.scd), and every
  /// request sent to a proxy that refuses it, so that a request to any host fails.
  private Dictionary<string, string> Environment() {
    Dictionary<string, string> environment = new() {
      ["HTTP_PROXY"] = "http://127.0.0.1:9",
      ["HTTPS_PROXY"] = "http://127.0.0.1:9",
      ["ALL_PROXY"] = "http://127.0.0.1:9",
      ["NO_PROXY"] = "",
    };
    foreach (string variable in new[] {
      "XDG_CONFIG_HOME", "XDG_CACHE_HOME", "XDG_DATA_HOME", "XDG_STATE_HOME",
    }) {
      environment[variable] = Path.Join(_home, variable);
    }

    return environment;
  }

  private Task<(int ExitCode, string Stdout, string Stderr)> Run(params string[] args) =>
      _lip.Run(args, _workspace, environment: Environment());

  /// A workspace with the game 1.21.0 of the build installed by a released lip, with its file.
  private void AddGame(string build = "") {
    string variant = build == "linux" ? "linux" : "";
    string ref_ = variant == "" ? "" : "#linux";
    string file = variant == "" ? "bedrock_server.exe" : "bedrock_server";
    AddFile(".lip/state.json", $$"""
        { "format": 4, "side": "server", "platform": "win-x64", "packages": [ {
          "manifest": { "format": 4, "id": "github.com/LiteLDev/bds", "version": "1.21.0",
            "variants": { "{{variant}}": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "{{variant}}", "explicit": true,
          "ref": "github.com/LiteLDev/bds{{ref_}}@1.21.0",
          "files": [ "{{file}}" ] } ] }
        """);
    AddFile(file, "server");
  }

  /// A package in the directory pkg of the workspace whose entry depends on the game by key.
  private void AddPackageNeeding(string key, string range) => AddFile("pkg/lip.toml", $$"""
      format = 4
      id = "example.com/needs-game"
      version = "1.0.0"

      [[variants.""]]
      side = "server"
      platform = "win-x64"
      deps = { "{{key}}" = "{{range}}" }
      """);

  [GeneratedRegex("""^\s*(?:"github\.com/LiteLDev/minecraft"|minecraft)\s*=\s*"1\.21\.0"\s*$""",
      RegexOptions.Multiline)]
  private static partial Regex MinecraftDependency();

  [GeneratedRegex("""LiteLDev/bds|^\s*"?bds"?\s*=""", RegexOptions.Multiline)]
  private static partial Regex BdsDependency();

  /// The modpack that lip pkg export writes names its game as minecraft.
  [Fact(Skip = PendingExport)]
  public async Task PkgExport_WritesTheGameAsMinecraft() {
    // Arrange
    AddGame();

    // Act
    (int exitCode, _, string stderr) = await Run(
        "pkg", "export", "out.zip", "--id", "example.com/pack", "--version", "1.0.0");

    // Assert
    Assert.True(exitCode == 0, stderr);
    using ZipArchive zip = ZipFile.OpenRead(Path.Join(_workspace, "out.zip"));
    using StreamReader reader = new(zip.GetEntry("lip.toml")!.Open(), Encoding.UTF8);
    string toml = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
    Assert.Matches(MinecraftDependency(), toml);
    Assert.DoesNotMatch(BdsDependency(), toml);
  }

  /// lip pkg migrate writes a dependency of a tooth.json on the server as one on minecraft.
  [Fact(Skip = PendingMigrate)]
  public async Task PkgMigrate_DependencyOnBds_WritesMinecraft() {
    // Arrange
    AddFile("tooth.json", """
        {
          "format_version": 3,
          "format_uuid": "289f771f-2c9a-4d73-9f3f-8492495a924d",
          "tooth": "github.com/test/repo",
          "version": "1.0.0",
          "info": { "name": "Test", "description": "Test", "tags": [] },
          "variants": [
            {
              "platform": "win-x64",
              "dependencies": { "github.com/LiteLDev/bds": "1.21.0" },
              "assets": []
            }
          ]
        }
        """);

    // Act
    (int exitCode, _, string stderr) = await Run("pkg", "migrate");

    // Assert
    Assert.True(exitCode == 0, stderr);
    string toml = File.ReadAllText(Path.Join(_workspace, "lip.toml"));
    Assert.Matches(MinecraftDependency(), toml);
    Assert.DoesNotMatch(BdsDependency(), toml);
  }

  /// A dependency on the game is satisfied by the game of the workspace, whichever name it has,
  /// as the host reports it: no builds list is read for it.
  [Theory(Skip = PendingU4)]
  [InlineData("github.com/LiteLDev/bds")]
  [InlineData("bds")]
  public async Task Install_DryRun_DependencyOnBds_IsSatisfiedByTheGame(string key) {
    // Arrange
    AddGame();
    AddPackageNeeding(key, "1.21.*");

    // Act
    (int exitCode, _, string stderr) = await Run("install", "./pkg", "--dry-run");

    // Assert
    Assert.True(exitCode == 0, stderr);
    Assert.Contains("example.com/needs-game", stderr);
  }

  [Theory(Skip = PendingU16)]
  [InlineData("github.com/LiteLDev/minecraft")]
  [InlineData("minecraft")]
  [InlineData("bds#windows")]
  public async Task Install_DryRun_DependencyOnMinecraft_IsSatisfiedByTheGame(string key) {
    // Arrange
    AddGame();
    AddPackageNeeding(key, "1.21.*");

    // Act
    (int exitCode, _, string stderr) = await Run("install", "./pkg", "--dry-run");

    // Assert
    Assert.True(exitCode == 0, stderr);
    Assert.Contains("example.com/needs-game", stderr);
  }

  /// The plan for a package that depends on minecraft is that for one that depends on bds.
  [Fact(Skip = PendingU16)]
  public async Task Install_DryRun_MinecraftAndBds_PlanTheSame() {
    // Arrange
    AddGame();

    // Act
    AddPackageNeeding("minecraft", "1.21.*");
    (int canonicalExit, string canonicalOut, string canonical) =
        await Run("install", "./pkg", "--dry-run");
    AddPackageNeeding("bds", "1.21.*");
    (int legacyExit, string legacyOut, string legacy) = await Run("install", "./pkg", "--dry-run");

    // Assert
    Assert.True(canonicalExit == 0, canonical);
    Assert.Equal((canonicalExit, canonicalOut, canonical), (legacyExit, legacyOut, legacy));
  }

  /// lip install of the game by either name, at the version that the workspace has, changes
  /// nothing and reads no network.
  [Theory(Skip = PendingU16)]
  [InlineData("minecraft@1.21.0")]
  [InlineData("github.com/LiteLDev/minecraft@1.21.0")]
  public async Task Install_DryRun_MinecraftAtTheVersionOfTheWorkspace_ChangesNothing(
      string argument) {
    // Arrange
    AddGame();

    // Act
    (int exitCode, _, string stderr) = await Run("install", argument, "--dry-run");

    // Assert
    Assert.True(exitCode == 0, stderr);
    Assert.DoesNotContain("client of Minecraft", stderr);
  }

  /// minecraft#linux is the Linux build of the game; bds#linux, its legacy name, plans the same.
  [Fact(Skip = PendingU16)]
  public async Task Install_DryRun_MinecraftLinuxAndBdsLinux_PlanTheSame() {
    // Arrange
    AddGame("linux");

    // Act
    AddPackageNeeding("minecraft#linux", "1.21.*");
    (int canonicalExit, string canonicalOut, string canonical) =
        await Run("install", "./pkg", "--dry-run");
    AddPackageNeeding("bds#linux", "1.21.*");
    (int legacyExit, string legacyOut, string legacy) = await Run("install", "./pkg", "--dry-run");

    // Assert
    Assert.True(canonicalExit == 0, canonical);
    Assert.Equal((canonicalExit, canonicalOut, canonical), (legacyExit, legacyOut, legacy));
  }

  /// lip uninstall never removes the game, by either name: its file and its record stay.
  [Theory(Skip = PendingUninstall)]
  [InlineData("bds")]
  [InlineData("github.com/LiteLDev/bds")]
  public Task Uninstall_TheGameByItsLegacyName_KeepsIt(string argument) =>
      Uninstall_TheGame_KeepsIt(argument);

  [Theory]
  [InlineData("minecraft")]
  [InlineData("github.com/LiteLDev/minecraft")]
  public async Task Uninstall_TheGame_KeepsIt(string argument) {
    // Arrange
    AddGame();
    string state = File.ReadAllText(Path.Join(_workspace, ".lip", "state.json"));

    // Act
    await Run("uninstall", argument, "--yes");

    // Assert
    Assert.Equal("server", File.ReadAllText(Path.Join(_workspace, "bedrock_server.exe")));
    string after = File.ReadAllText(Path.Join(_workspace, ".lip", "state.json"));
    Assert.True(
        after == state || after.Contains("\"game\"", StringComparison.Ordinal),
        after);
  }
}
