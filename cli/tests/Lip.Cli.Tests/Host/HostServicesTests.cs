using System.IO.Abstractions.TestingHelpers;
using System.IO.Compression;
using Flurl;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Host;
using Lip.Sdk.Versions;
using Moq;

using GameVersion = Lip.Sdk.Versions.GameVersion;

namespace Lip.Cli.Tests.Host;

/// What lip does as the host of the SDK besides running commands: confirming the game
/// (UserInteractionConfirmer) and installing it (BdsGameProvider).
public class HostServicesTests {
  private static readonly GameVersion _game = new("1.21.0", "1.21.0", null, "");

  private readonly Mock<IUserInteraction> _ui = new();

  public HostServicesTests() {
    _ui.Setup(u => u.PrintInfo(It.IsAny<string>())).Returns(Task.CompletedTask);
  }

  [Theory]
  [InlineData(GameConsent.Never, false)]
  [InlineData(GameConsent.Always, true)]
  public async Task ConfirmGame_OutsideASetupNever_InTheSetupOfLipUpdateAlways(
      GameConsent game, bool expected) {
    // Arrange (protocol/lip-workspace.7.scd, "The game"): -y answers no question about the game.
    UserInteractionConfirmer confirmer = new(_ui.Object) { AssumeYes = true, Game = game };

    // Act
    bool confirmed = await confirmer.ConfirmGameAsync(
        null, _game, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(expected, confirmed);
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }

  [Theory]
  [InlineData("yes", true)]
  [InlineData("no", false)]
  public async Task ConfirmGame_InASetup_AsksForTheLicense(string answer, bool expected) {
    // Arrange (protocol/lip-setup.1.scd, "The license")
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync(answer);
    UserInteractionConfirmer confirmer = new(_ui.Object) { Game = GameConsent.License };

    // Act
    bool confirmed = await confirmer.ConfirmGameAsync(
        new GameVersion("1.20.0", "1.20.0", null, ""), _game, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(expected, confirmed);
    _ui.Verify(u => u.PrintInfo(It.Is<string>(m => m.Contains("End User License Agreement"))));
  }

  [Fact]
  public async Task ConfirmGame_InASetupWithAcceptEula_AgreesWithoutAsking() {
    // Arrange
    UserInteractionConfirmer confirmer = new(_ui.Object) {
      Game = GameConsent.License,
      AcceptEula = true,
    };

    // Act & Assert
    Assert.True(await confirmer.ConfirmGameAsync(
        null, _game, TestContext.Current.CancellationToken));
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }

  [Fact]
  public async Task ConfirmGame_InASetupThatCannotAsk_DoesNotAgree() {
    // Arrange (protocol/lip-sdk.3.scd, "Unattended hosts")
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ThrowsAsync(new CannotAskException("no terminal"));
    UserInteractionConfirmer confirmer = new(_ui.Object) { Game = GameConsent.License };

    // Act & Assert
    Assert.False(await confirmer.ConfirmGameAsync(
        null, _game, TestContext.Current.CancellationToken));
  }

  [Theory]
  [InlineData(true, null)]
  [InlineData(false, "yes")]
  [InlineData(false, null)]
  public async Task ConfirmHooks_Yes_PreparesTheSystemThere(bool assumeYes, string? answer) {
    // Arrange (protocol/lip-workspace.7.scd, "Carrying out an operation", step 4): with -y, with
    // the answer yes, and when no package needs a confirmation.
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync(answer!);
    Mock<ISystemPreparer> preparer = new();
    UserInteractionConfirmer confirmer = new(_ui.Object, preparer.Object, () => "/ws") {
      AssumeYes = assumeYes,
      AcceptRosettaLicense = true,
    };
    IReadOnlyList<HookConfirmation> packages = answer is null && !assumeYes
        ? []
        : [new("example.com/a", "1.0.0", false, ["post_install: x"])];

    // Act
    bool yes = await confirmer.ConfirmHooksAsync(packages, TestContext.Current.CancellationToken);

    // Assert
    Assert.True(yes);
    preparer.Verify(
        p => p.Prepare("win-x64", "/ws", true, It.IsAny<CancellationToken>()), Times.Once);
    _ui.Verify(
        u => u.Ask(It.IsAny<string>()), packages.Count > 0 && !assumeYes ? Times.Once() : Times.Never());
  }

  [Fact]
  public async Task ConfirmHooks_No_StillPreparesTheSystem() {
    // Arrange: the hook commands of packages already confirmed may still run.
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("no");
    Mock<ISystemPreparer> preparer = new();
    UserInteractionConfirmer confirmer = new(_ui.Object, preparer.Object, () => "/ws");

    // Act
    bool yes = await confirmer.ConfirmHooksAsync(
        [new("example.com/a", "1.0.0", false, ["post_install: x"])],
        TestContext.Current.CancellationToken);

    // Assert
    Assert.False(yes);
    preparer.Verify(
        p => p.Prepare("win-x64", "/ws", false, It.IsAny<CancellationToken>()), Times.Once);
  }

  [Fact]
  public async Task ConfirmHooks_PreparingFails_ThrowsTheFailureOfLip() {
    // Arrange: an early failure, with the code of lip.
    Mock<ISystemPreparer> preparer = new();
    preparer
        .Setup(p => p.Prepare(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
        .ThrowsAsync(new SystemDependencyException("no Wine"));
    UserInteractionConfirmer confirmer = new(_ui.Object, preparer.Object, () => "/ws");

    // Act & Assert
    await Assert.ThrowsAsync<SystemDependencyException>(
        () => confirmer.ConfirmHooksAsync([], TestContext.Current.CancellationToken));
    Assert.Equal("ERR_SYSTEM_DEPENDENCY", SystemDependencyException.ErrorCode);
  }

  [Fact]
  public async Task ConfirmHooks_AssumeYes_RunsThemWithoutAsking() {
    // Arrange (-y, --yes)
    UserInteractionConfirmer confirmer = new(_ui.Object) { AssumeYes = true };

    // Act & Assert
    Assert.True(await confirmer.ConfirmHooksAsync(
        [new("example.com/a", "1.0.0", false, ["post_install: x"])],
        TestContext.Current.CancellationToken));
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }

  [Theory]
  [InlineData("linux", "bin-linux/bedrock-server-1.21.0.03.zip", "bedrock_server")]
  [InlineData("windows", "bin-win/bedrock-server-1.21.0.04.zip", "bedrock_server.exe")]
  [InlineData("", "bin-win/bedrock-server-1.21.0.04.zip", "bedrock_server.exe")]
  public async Task Install_BuildHint_ChoosesTheBuild(string hint, string zip, string server) {
    // Arrange (minecraft#linux and bds#linux name the Linux server, protocol/lip-package.7.scd)
    MockFileSystem fs = new();
    string root = fs.Path.GetFullPath("ws");
    fs.Directory.CreateDirectory(root);
    Mock<IFileDownloader> downloader = new();
    downloader
        .Setup(d => d.Download(
            It.IsAny<Url>(), It.IsAny<Action<byte[], Url>?>(), It.IsAny<bool>()))
        .ReturnsAsync(Zip(server));
    Mock<ISystemPreparer> preparer = new();
    BdsGameProvider provider = new(
        fs, _ui.Object, downloader.Object, preparer.Object,
        listBuilds: (platform, _) => Task.FromResult<IReadOnlyList<GameVersion>>(
            platform == "linux-x64"
                ? [Versions.ParseGame("1.21.0.03")!]
                : [Versions.ParseGame("1.21.0.04")!]));

    // Act
    await provider.InstallAsync(
        root, _game, hint, Mock.Of<IReporter>(), TestContext.Current.CancellationToken);

    // Assert
    downloader.Verify(d => d.Download(
        It.Is<Url>(u => u.ToString() == "https://www.minecraft.net/bedrockdedicatedserver/" + zip),
        It.IsAny<Action<byte[], Url>?>(), It.IsAny<bool>()));
    Assert.True(fs.File.Exists(fs.Path.Join(root, server)));
    // Only the Windows server needs the system prepared.
    preparer.Verify(
        p => p.Prepare(It.IsAny<string>(), root, false, It.IsAny<CancellationToken>()),
        hint == "linux" ? Times.Never() : Times.Once());
  }

  [Fact]
  public async Task Install_UnknownBuildHint_Throws() {
    // Arrange
    BdsGameProvider provider = new(
        new MockFileSystem(), _ui.Object, Mock.Of<IFileDownloader>(),
        listBuilds: (_, _) => Task.FromResult<IReadOnlyList<GameVersion>>([]));

    // Act & Assert
    await Assert.ThrowsAsync<ArgumentException>(() => provider.InstallAsync(
        "/ws", _game, "android", Mock.Of<IReporter>(), TestContext.Current.CancellationToken));
  }

  private static byte[] Zip(string file) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create)) {
      using StreamWriter writer = new(zip.CreateEntry(file).Open());
      writer.Write("server");
    }

    return stream.ToArray();
  }
}
