using Lip.Sdk.Mcmod;
using Semver;

namespace Lip.Sdk.Tests.Acceptance;

/// The game is installed by the host, not by the SDK (D3 and D6 of the SDK alignment;
/// prot/lip-sdk.3.scd, "Host interfaces"): installing the game, or changing its version, is a
/// call to GameProvider.install that the SDK makes outside its transaction, and the SDK itself
/// never downloads a build of the game. The builds of the server, from www.minecraft.net, are an
/// effect of the host lip (prot/effects.yaml), which the SDK does not touch.
public sealed class HostGameTests : IDisposable {
  private const string PendingU4 =
      "pending U4: the SDK installs the game through IGameProvider outside its transaction"
      + " (D6); on main it downloads and places the server itself";

  private const string GameDownloads = "https://www.minecraft.net/";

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

  /// A setup of the game alone, as a dry run.
  [Fact(Skip = PendingU4)]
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
  [Fact(Skip = PendingU4)]
  public async Task Install_NeedingTheGame_InAWorkspaceWithoutOne_DownloadsNoBuildOfTheGame() {
    // Arrange
    string package = _ws.AddPackage(
        "pkg", "example.com/needs-game", """{ "bds": "1.21.0" }""");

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
}
