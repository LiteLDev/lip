using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Internal.Mcmod;
using Semver;

namespace Lip.Sdk.Tests.Acceptance;

/// The game through the host (D6′ of the SDK alignment; protocol/lip-sdk.3.scd, "Host interfaces";
/// protocol/lip-workspace.7.scd, "The game"; protocol/lip-setup.1.scd): a setup, of lip setup or of
/// lip install of a modpack, that needs a game the workspace does not have asks the host
/// (Confirmer.confirmGame) and, when it agrees, has the host install the game
/// (GameProvider.install) before the transaction; when it declines, the operation fails and
/// changes nothing. minecraft#v and its alias bds#v ask for the same game, of the build v.
public sealed class GameProviderTests : IDisposable {
  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public GameProviderTests() =>
      _net.ServeServerBuilds(File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));

  public void Dispose() => _net.Dispose();

  /// Every file of the workspace with its content, but the lock of the workspace, which any
  /// operation may create (protocol/lip-workspace.7.scd, "The .lip directory").
  private SortedDictionary<string, string> Snapshot() => new(
      _ws.Fs.AllFiles
          .Where(f => f.StartsWith(_ws.Root, StringComparison.Ordinal)
              && f != _ws.Path(".lip/lock"))
          .ToDictionary(f => f, f => _ws.Fs.File.ReadAllText(f)),
      StringComparer.Ordinal);

  private JsonNode State() =>
      JsonNode.Parse(_ws.Fs.File.ReadAllText(_ws.Path(".lip/state.json")))!;

  private void AssertNoGameRepositoryContacted() {
    foreach (string repository in RecordingNetwork.GameRepositories) {
      Assert.False(_net.Contacted(repository), string.Join("\n", _net.Requests));
    }
  }

  private Task<OperationResult> Setup(bool dryRun = false) => _ws.Client.Setup(
      new McmodSetupRequest(SemVersion.Parse("1.21.0"), GameBuild.Windows, Loader: false),
      dryRun,
      cancellationToken: TestContext.Current.CancellationToken,
      acceptEula: true);

  private Task<OperationResult> InstallPack(string game, string range = "1.21.0") =>
      _ws.Client.Install(
          [_ws.AddPackage(
              "pack", "example.com/pack",
              JsonSerializer.Serialize(new Dictionary<string, string> {
                ["@modpack"] = "*",
                [game] = range,
              }))],
          dryRun: false,
          cancellationToken: TestContext.Current.CancellationToken,
          acceptEula: true);

  [Fact]
  public async Task Setup_Confirmed_HasTheHostInstallTheGameBeforeTheTransaction() {
    // Arrange
    _ws.Games.ConfirmGame = true;

    // Act
    await Setup();

    // Assert
    Assert.Equal(["none -> 1.21.0.03 windows"], _ws.Games.GameQuestions);
    Assert.Equal([("1.21.0.03 windows", false)], _ws.Games.Installs);
    JsonNode game = State()["game"]!;
    Assert.Equal("1.21.0.03", (string?)game["build"]);
    Assert.Equal("windows", (string?)game["build_hint"]);
    Assert.DoesNotContain(
        _net.Urls, url => url.StartsWith("https://www.minecraft.net/", StringComparison.Ordinal));
    AssertNoGameRepositoryContacted();
  }

  [Fact]
  public async Task Setup_Declined_FailsAndChangesNothing() {
    // Arrange
    SortedDictionary<string, string> before = Snapshot();

    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => Setup());
    Assert.Equal(before, Snapshot());
    Assert.Empty(_ws.Games.Installs);
    Assert.Null(_ws.Games.Installed);
  }

  [Fact]
  public async Task Setup_DryRun_InstallsNoGame() {
    // Arrange
    _ws.Games.ConfirmGame = true;
    SortedDictionary<string, string> before = Snapshot();

    // Act
    await Setup(dryRun: true);

    // Assert
    Assert.Equal(before, Snapshot());
    Assert.Empty(_ws.Games.Installs);
  }

  /// A modpack in a workspace without a game: its game, by either name and build, is what the
  /// host is asked to install, before the transaction.
  [Theory]
  [InlineData("minecraft", "windows")]
  [InlineData("bds", "windows")]
  [InlineData("github.com/LiteLDev/minecraft#windows", "windows")]
  [InlineData("minecraft#linux", "linux")]
  [InlineData("bds#linux", "linux")]
  [InlineData("github.com/LiteLDev/bds#linux", "linux")]
  public async Task Install_Modpack_WithoutAGame_HasTheHostInstallItsGame(
      string game, string build) {
    // Arrange
    _ws.Games.ConfirmGame = true;

    // Act
    await InstallPack(game);

    // Assert
    (string install, bool inTransaction) = Assert.Single(_ws.Games.Installs);
    Assert.Equal($"1.21.0.03 {build}", install);
    Assert.False(inTransaction);
    Assert.Equal(build, (string?)State()["game"]!["build_hint"]);
    Assert.Contains(
        State()["packages"]!.AsArray(),
        p => (string?)p!["manifest"]!["id"] == "example.com/pack");
    AssertNoGameRepositoryContacted();
  }

  /// bds#linux is minecraft#linux: the host is asked the same questions and installs the same.
  [Fact]
  public async Task Install_Modpack_BdsLinuxAndMinecraftLinux_AskTheSame() {
    // Arrange
    AcceptanceWorkspace other = new();
    _ws.Games.ConfirmGame = true;
    other.Games.ConfirmGame = true;

    // Act
    await InstallPack("minecraft#linux");
    await other.Client.Install(
        [other.AddPackage(
            "pack", "example.com/pack", """{ "@modpack": "*", "bds#linux": "1.21.0" }""")],
        dryRun: false,
        cancellationToken: TestContext.Current.CancellationToken,
        acceptEula: true);

    // Assert
    Assert.Equal(_ws.Games.GameQuestions, other.Games.GameQuestions);
    Assert.Equal(_ws.Games.Installs, other.Games.Installs);
  }

  /// A modpack whose game the host declines to install fails and changes nothing.
  [Fact]
  public async Task Install_Modpack_GameDeclined_FailsAndChangesNothing() {
    // Arrange
    SortedDictionary<string, string> before = Snapshot();

    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => InstallPack("minecraft"));
    Assert.Single(_ws.Games.GameQuestions);
    Assert.Empty(_ws.Games.Installs);
    Assert.Equal(
        before.Keys,
        Snapshot().Keys.Where(k => !k.StartsWith(_ws.Path("pack"), StringComparison.Ordinal)));
  }

  /// A modpack whose game the workspace has keeps it: the host is asked nothing about the game
  /// (protocol/lip-setup.1.scd: the setup keeps a game of G and of the build B).
  [Fact]
  public async Task Install_Modpack_GameOfTheWorkspace_IsKept() {
    // Arrange
    _ws.AddGame("1.21.0");

    // Act
    await InstallPack("minecraft", "1.21.0");

    // Assert
    Assert.Empty(_ws.Games.GameQuestions);
    Assert.Empty(_ws.Games.Installs);
  }
}
