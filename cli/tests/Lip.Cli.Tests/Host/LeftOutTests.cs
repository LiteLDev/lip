using System.IO.Abstractions.TestingHelpers;
using System.Net;
using System.Text;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Tests.Tui;
using Lip.Sdk.Internal.Storage;
using Moq;

namespace Lip.Cli.Tests.Host;

/// lip names the packages that a setup leaves out and asks the user whether to uninstall them,
/// from LipClient.PlanSetupAsync / LipClient.PlanAsync (protocol/lip-setup.1.scd, "Setting up";
/// protocol/lip-install.1.scd, "Setting up"; protocol/lip-sdk.3.scd, "Workspace setup").
public class LeftOutTests {
  private static readonly SetupPlan _leftOut = new([], ["example.com/alpha"]);

  private readonly Mock<IUserInteraction> _ui = new();
  private readonly LipWorkspace _client;

  public LeftOutTests() {
    _ui.Setup(u => u.PrintInfo(It.IsAny<string>())).Returns(Task.CompletedTask);
    _ui.Setup(u => u.PrintWarning(It.IsAny<string>())).Returns(Task.CompletedTask);
    _ui.Setup(u => u.ReportProgress(It.IsAny<Progress>(), It.IsAny<string>()))
        .Returns(Task.CompletedTask);
    _client = LipClients.Create(new MockFileSystem(), _ui.Object, workspace: "/ws");
  }

  private static StateFile StateWith(params (string Id, string Variant, bool Explicit)[] packages) =>
      new(
          4,
          "server",
          "win-x64",
          new StateGame("1.26.60.6", "windows"),
          [
            .. packages.Select(p => new StatePackage(
                LipClient.ParsePackageFile(Encoding.UTF8.GetBytes(
                    $"format = 4\nid = \"{p.Id}\"\nversion = \"1.0.0\"\n"
                    + "[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n")),
                p.Variant,
                p.Explicit,
                $"{p.Id}@1.0.0",
                null,
                [],
                null,
                [])),
          ]);

  [Fact]
  public async Task ConfirmLeftOut_Yes_NamesThemAndGoesOn() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("yes");

    // Act
    await LipClients.ConfirmLeftOutAsync(_client, () => Task.FromResult(_leftOut));

    // Assert
    _ui.Verify(u => u.PrintWarning(It.Is<string>(m => m.Contains("example.com/alpha"))), Times.Once);
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);
  }

  [Fact]
  public async Task ConfirmLeftOut_MutesReporterDuringPlanning_NoDryRunLeakage() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("yes");

    // Act
    await LipClients.ConfirmLeftOutAsync(_client, () => {
      _client.Host.Reporter!.Info("Dry run: would install LeviLamina 26.60.14 (3 files)");
      _client.Host.Reporter!.Warning("Dry run: warning");
      _client.Host.Reporter!.Progress(
          new Progress("dl", ProgressStage.Download, null, ProgressUnit.Bytes, 50, 100, false));
      return Task.FromResult(_leftOut);
    });

    // Assert: nothing from planning leaked, while post-planning prompt still printed.
    _ui.Verify(u => u.PrintInfo(It.IsAny<string>()), Times.Never);
    _ui.Verify(u => u.ReportProgress(It.IsAny<Progress>(), It.IsAny<string>()), Times.Never);
    _ui.Verify(u => u.PrintWarning(It.Is<string>(m => m.Contains("Dry run:"))), Times.Never);
    _ui.Verify(u => u.PrintWarning(It.Is<string>(m => m.Contains("example.com/alpha"))), Times.Once);

    // Reporter works again after ConfirmLeftOutAsync returns.
    _client.Host.Reporter!.Info("Installing LeviLamina 26.60.14");
    _ui.Verify(u => u.PrintInfo("Installing LeviLamina 26.60.14"), Times.Once);
  }

  [Fact]
  public async Task ConfirmLeftOut_NotYes_Fails() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("no");

    // Act & Assert
    LipException ex = await Assert.ThrowsAsync<LipException>(
        () => LipClients.ConfirmLeftOutAsync(_client, () => Task.FromResult(_leftOut)));
    Assert.Contains("did not confirm", ex.Message);
  }

  [Fact]
  public async Task ConfirmLeftOut_CannotAsk_FailsNamingThem() {
    // Arrange
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ThrowsAsync(new CannotAskException("no terminal"));

    // Act & Assert
    LipException ex = await Assert.ThrowsAsync<LipException>(
        () => LipClients.ConfirmLeftOutAsync(_client, () => Task.FromResult(_leftOut)));
    Assert.Contains("lip uninstall example.com/alpha", ex.Message);
  }

  [Fact]
  public async Task ConfirmLeftOut_NoneLeftOutOrDryRunFails_AsksNothing() {
    // Act
    await LipClients.ConfirmLeftOutAsync(
        _client, () => Task.FromResult(new SetupPlan([], [])));
    await LipClients.ConfirmLeftOutAsync(
        _client, () => throw new LipException(ErrorCodes.PkgOperationFailed, "fails"));

    // Assert
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }

  private static string Recorded(string id, bool isExplicit) => $$"""
      { "manifest": { "format": 4, "id": "{{id}}", "version": "1.0.0",
          "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
        "variant": "", "explicit": {{(isExplicit ? "true" : "false")}},
        "ref": "{{id}}", "commit": "0123456789abcdef0123456789abcdef01234567", "files": [] }
      """;

  private static string StateJson(params string[] packages) => $$"""
      { "format": 4, "side": "server", "platform": "win-x64",
        "game": { "build": "1.26.60.6", "build_hint": "windows" },
        "packages": [ {{string.Join(", ", packages)}} ] }
      """;

  /// How many requests the preflight of a setup sent for a workspace with these files.
  private async Task<int> PreflightRequests(string? state, bool toothLock = false) {
    MockFileSystem fs = new();
    string root = fs.Path.GetFullPath("preflight");
    fs.AddDirectory(root);
    if (state is not null) {
      fs.AddFile(fs.Path.Join(root, ".lip", "state.json"), new MockFileData(state));
    }

    if (toothLock) {
      fs.AddFile(
          fs.Path.Join(root, "tooth_lock.json"),
          new MockFileData("""{ "format_version": 3, "packages": [] }"""));
    }

    int requests = 0;
    FakeHttpHandler transport = new((_, _) => {
      Interlocked.Increment(ref requests);
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    });
    LipWorkspace client = TuiHarness.CreateWorkspace(
        fs, _ui.Object, null, root, transport: transport);
    CancellationToken token = TestContext.Current.CancellationToken;
    using (Lip.Sdk.Internal.Infrastructure.SdkTestHooks.Use(fs)) {
      LipClient lip = await client.ConfiguredLipAsync(TestContext.Current.CancellationToken);
      await LipClients.ConfirmLeftOutAsync(
          client, lip, new SetupRequest(null, "windows", false, null, []), token);
    }

    return Volatile.Read(ref requests);
  }

  [Fact]
  public async Task ConfirmLeftOut_NothingToLeaveOut_SkipsThePreflight() {
    // REQ-WKS-005: a setup can leave out only explicitly installed packages other than the
    // loader (protocol/lip-setup.1.scd, "Setting up").
    Assert.Equal(0, await PreflightRequests(null));
    Assert.Equal(0, await PreflightRequests(StateJson()));
    Assert.Equal(0, await PreflightRequests(StateJson(
        Recorded("github.com/LiteLDev/LeviLamina", true),
        Recorded("github.com/LiteLDev/CrashLogger", false))));
  }

  [Fact]
  public async Task ConfirmLeftOut_ExplicitPackageOrLegacyLock_RunsThePreflight() {
    // REQ-WKS-005
    Assert.True(await PreflightRequests(StateJson(
        Recorded("github.com/LiteLDev/LeviLamina", true),
        Recorded("example.com/alpha", true))) > 0);
    Assert.True(await PreflightRequests(null, toothLock: true) > 0);
  }

  [Fact]
  public async Task ConfirmLeftOutForPlan_UninstalledExplicitMod_PromptsAndMutesPlan() {
    // Arrange
    StateFile state = StateWith(
        ("github.com/LiteLDev/LeviLamina", "", true),
        ("example.com/kept-mod", "", true),
        ("example.com/implicit-dep", "", false));
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("yes");

    // Act
    await LipClients.ConfirmLeftOutForPlanAsync(_client, state, () => {
      _client.Host.Reporter!.Info("Dry run: would uninstall example.com/kept-mod");
      IReadOnlyList<PlannedPackage> planned = [
        new PlannedPackage("github.com/LiteLDev/LeviLamina", "26.60.14", "uninstall", false),
        new PlannedPackage("example.com/implicit-dep", "1.0.0", "uninstall", false),
        new PlannedPackage("example.com/kept-mod", "1.0.0", "uninstall", false),
      ];
      return Task.FromResult(planned);
    });

    // Assert: only the explicit non-loader mod is named; dry-run info was muted.
    _ui.Verify(u => u.PrintInfo(It.IsAny<string>()), Times.Never);
    _ui.Verify(
        u => u.PrintWarning(It.Is<string>(
            m => m.Contains("example.com/kept-mod")
                && !m.Contains("LeviLamina")
                && !m.Contains("implicit-dep"))),
        Times.Once);
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Once);
  }

  [Fact]
  public async Task ConfirmLeftOutForPlan_Declined_Fails() {
    StateFile state = StateWith(("example.com/kept-mod", "", true));
    _ui.Setup(u => u.Ask(It.IsAny<string>())).ReturnsAsync("no");

    LipException ex = await Assert.ThrowsAsync<LipException>(() =>
        LipClients.ConfirmLeftOutForPlanAsync(
            _client,
            state,
            () => Task.FromResult<IReadOnlyList<PlannedPackage>>([
              new PlannedPackage("example.com/kept-mod", "1.0.0", "uninstall", false),
            ])));

    Assert.Contains("did not confirm", ex.Message);
  }

  [Fact]
  public async Task ConfirmLeftOutForPlan_NoExplicitMods_ShortCircuitsWithoutPlanning() {
    bool called = false;
    StateFile loaderOnly = StateWith(("github.com/LiteLDev/LeviLamina", "", true));

    await LipClients.ConfirmLeftOutForPlanAsync(_client, null, () => {
      called = true;
      return Task.FromResult<IReadOnlyList<PlannedPackage>>([]);
    });
    await LipClients.ConfirmLeftOutForPlanAsync(_client, loaderOnly, () => {
      called = true;
      return Task.FromResult<IReadOnlyList<PlannedPackage>>([]);
    });

    Assert.False(called);
    _ui.Verify(u => u.Ask(It.IsAny<string>()), Times.Never);
  }
}
