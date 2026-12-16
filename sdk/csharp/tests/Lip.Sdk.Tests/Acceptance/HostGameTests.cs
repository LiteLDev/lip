using System.Text.Json.Nodes;
using Lip.Sdk.Mcmod;
using Semver;

namespace Lip.Sdk.Tests.Acceptance;

/// The game belongs to the host (D3′ and D6′ of the SDK alignment; prot/lip-sdk.3.scd, "Host
/// interfaces"; prot/lip-workspace.7.scd, "The game"):
/// - The SDK never downloads a build of the game: the builds of the server, from
///   www.minecraft.net, are an effect of the host lip (prot/effects.yaml).
/// - When install or update needs a game that the workspace does not have, the SDK asks the host
///   (Confirmer.confirmGame) and, if it agrees, has GameProvider.install install it before its
///   transaction; if it declines, the operation fails and changes nothing.
/// - The SDK never removes the game: uninstalling leaves its files and its record.
/// - The state file records the game as game {build, build_hint}, not as a package.
public sealed class HostGameTests : IDisposable {
  private const string PendingHost =
      "pending #550 and #544: the SDK installs the game through IGameProvider, which lip"
      + " implements (D6′); on main the SDK downloads and places the server itself";

  private const string PendingEngine =
      "pending #550: the game is not a package; the SDK never removes it and records it as"
      + " game {build, build_hint} (D6′); on main it is a package of github.com/LiteLDev/bds";

  private const string GameDownloads = "https://www.minecraft.net/";

  private const string Mod = "example.com/mod";

  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public HostGameTests() =>
      _net.ServeServerBuilds(File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));

  public void Dispose() => _net.Dispose();

  private void AssertTheSdkDownloadedNoGame() {
    Assert.DoesNotContain(
        _net.Urls, url => url.StartsWith(GameDownloads, StringComparison.OrdinalIgnoreCase));
    foreach (string repository in RecordingNetwork.GameRepositories) {
      Assert.False(_net.Contacted(repository), string.Join("\n", _net.Requests));
    }
  }

  /// Every file of the workspace with its content, but the lock of the workspace, which any
  /// operation may create (prot/lip-workspace.7.scd, "The .lip directory").
  private SortedDictionary<string, string> Snapshot() => new(
      _ws.Fs.AllFiles
          .Where(f => f.StartsWith(_ws.Root, StringComparison.Ordinal)
              && f != _ws.Path(".lip/lock"))
          .ToDictionary(f => f, f => _ws.Fs.File.ReadAllText(f)),
      StringComparer.Ordinal);

  /// The game 1.21.0 with its file, and the mod with its file, installed.
  private void AddGameAndMod() {
    _ws.AddFile("bedrock_server.exe", "server");
    _ws.AddFile("mods/mod.dll", "mod");
    _ws.AddGame("1.21.0", files: ["bedrock_server.exe"], packages: $$"""
        { "manifest": { "format": 4, "id": "{{Mod}}", "version": "1.0.0",
            "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "", "explicit": true, "ref": "{{Mod}}@1.0.0",
          "commit": "{{new string('a', 40)}}", "files": [ "mods/mod.dll" ] }
        """);
  }

  private void AssertTheGameIsKept() {
    Assert.True(_ws.Fs.File.Exists(_ws.Path("bedrock_server.exe")));
    Assert.Equal("server", _ws.Fs.File.ReadAllText(_ws.Path("bedrock_server.exe")));
    Assert.NotNull(_ws.RecordedGame());
  }

  #region Installing the game

  /// A setup of the game alone, as a dry run.
  [Fact(Skip = PendingHost)]
  public async Task Setup_DryRun_GameAlone_DownloadsNoBuildOfTheGame() {
    // Act
    await Record.ExceptionAsync(() => _ws.Client.Setup(
        new SetupRequest(SemVersion.Parse("1.21.0"), GameBuild.Windows, Loader: false),
        dryRun: true,
        cancellationToken: TestContext.Current.CancellationToken,
        acceptEula: true));

    // Assert
    AssertTheSdkDownloadedNoGame();
  }

  /// lip install of a package that depends on the game, in a workspace without one, by the
  /// legacy name that main already reads as the game of the server.
  [Fact(Skip = PendingHost)]
  public async Task Install_NeedingTheGame_InAWorkspaceWithoutOne_DownloadsNoBuildOfTheGame() {
    // Arrange
    string package =
        _ws.AddPackage("pkg", "example.com/needs-game", """{ "bds": "1.21.0" }""");

    // Act
    await Record.ExceptionAsync(() => _ws.Client.Install(
        [package],
        dryRun: false,
        cancellationToken: TestContext.Current.CancellationToken,
        acceptEula: true,
        confirmed: true,
        assumeYes: true));

    // Assert
    AssertTheSdkDownloadedNoGame();
  }

  /// When the host does not agree to install the game (here: the user cannot be asked and
  /// nothing was confirmed), the operation fails and changes nothing.
  [Theory]
  [InlineData("bds")]
  [InlineData("minecraft")]
  public async Task Install_GameNotConfirmed_InAWorkspaceWithoutOne_FailsAndChangesNothing(
      string key) {
    // Arrange
    string package =
        _ws.AddPackage("pkg", "example.com/needs-game", $$"""{ "{{key}}": "1.21.0" }""");
    SortedDictionary<string, string> before = Snapshot();

    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => _ws.Client.Install(
        [package], dryRun: false, cancellationToken: TestContext.Current.CancellationToken));
    Assert.Equal(before, Snapshot());
    AssertTheSdkDownloadedNoGame();
  }

  /// The same for a package that needs another version of the game than the workspace has: the
  /// game is not upgraded unless the host agrees.
  [Theory]
  [InlineData("bds")]
  [InlineData("minecraft")]
  public async Task Install_GameUpgradeNotConfirmed_FailsAndKeepsTheGame(string key) {
    // Arrange
    AddGameAndMod();
    string package =
        _ws.AddPackage("pkg", "example.com/needs-game", $$"""{ "{{key}}": "1.21.130" }""");
    SortedDictionary<string, string> before = Snapshot();

    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => _ws.Client.Install(
        [package], dryRun: false, cancellationToken: TestContext.Current.CancellationToken));
    Assert.Equal(before, Snapshot());
    Assert.Equal("1.21.0", _ws.RecordedGame());
    AssertTheSdkDownloadedNoGame();
  }

  #endregion

  #region Uninstalling

  /// Uninstalling every package leaves the game, its files and its record.
  [Fact]
  public async Task Uninstall_EveryPackage_KeepsTheGame() {
    // Arrange
    AddGameAndMod();

    // Act
    await _ws.Client.Uninstall(
        [Mod], dryRun: false, cancellationToken: TestContext.Current.CancellationToken,
        confirmed: true, assumeYes: true);

    // Assert
    Assert.False(_ws.Fs.File.Exists(_ws.Path("mods/mod.dll")));
    AssertTheGameIsKept();
    Assert.Equal("1.21.0", _ws.RecordedGame());
  }

  /// The game cannot be uninstalled, by either name: its files and its record stay, whether the
  /// command fails or does nothing.
  [Theory(Skip = PendingEngine)]
  [InlineData("bds")]
  [InlineData("github.com/LiteLDev/bds")]
  public async Task Uninstall_TheGameByItsLegacyName_KeepsIt(string argument) {
    // Arrange
    AddGameAndMod();

    // Act
    await Record.ExceptionAsync(() => _ws.Client.Uninstall(
        [argument], dryRun: false, cancellationToken: TestContext.Current.CancellationToken,
        confirmed: true, assumeYes: true));

    // Assert
    AssertTheGameIsKept();
    Assert.True(_ws.Fs.File.Exists(_ws.Path("mods/mod.dll")));
  }

  [Theory]
  [InlineData("minecraft")]
  [InlineData("github.com/LiteLDev/minecraft")]
  public async Task Uninstall_TheGameByItsName_KeepsIt(string argument) {
    // Arrange
    AddGameAndMod();

    // Act
    await Record.ExceptionAsync(() => _ws.Client.Uninstall(
        [argument], dryRun: false, cancellationToken: TestContext.Current.CancellationToken,
        confirmed: true, assumeYes: true));

    // Assert
    AssertTheGameIsKept();
    Assert.True(_ws.Fs.File.Exists(_ws.Path("mods/mod.dll")));
  }

  #endregion

  #region The record of the game

  /// A workspace that a released lip set up, whose state file records the game as a package of
  /// github.com/LiteLDev/bds, records it as game {build, build_hint} once an operation writes
  /// the state file; no package is the game.
  [Fact(Skip = PendingEngine)]
  public async Task Install_StateFileOfAReleasedLip_RecordsTheGameAsGame() {
    // Arrange
    AddGameAndMod();
    string package = _ws.AddPackage("pkg", "example.com/other", "{}");

    // Act
    await _ws.Client.Install(
        [package], dryRun: false, cancellationToken: TestContext.Current.CancellationToken,
        confirmed: true, assumeYes: true);

    // Assert
    JsonNode state = JsonNode.Parse(_ws.Fs.File.ReadAllText(_ws.Path(".lip/state.json")))!;
    JsonObject game = Assert.IsType<JsonObject>(state["game"]);
    Assert.False(string.IsNullOrEmpty((string?)game["build"]));
    Assert.Equal("windows", (string?)game["build_hint"]);
    Assert.DoesNotContain(
        state["packages"]!.AsArray(),
        p => ((string?)p!["manifest"]!["id"])!.StartsWith(
            "github.com/LiteLDev/", StringComparison.OrdinalIgnoreCase)
            && RecordingNetwork.GameRepositories.Contains(
                (string?)p["manifest"]!["id"], StringComparer.OrdinalIgnoreCase));
    Assert.DoesNotContain("explicit", game.Select(m => m.Key));
    AssertTheGameIsKept();
  }

  #endregion
}
