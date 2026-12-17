using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PublicApi;
using Moq;
using Semver;

using GameVersion = Lip.Sdk.Versions.GameVersion;

namespace Lip.Sdk.RegressionTests.PublicApi;

public class LipClientTests {
  public record WorkflowBaseStep();
  public record WorkflowInstallStep(List<string> Packages) : WorkflowBaseStep;
  public record WorkflowUninstallStep(List<string> Packages) : WorkflowBaseStep;
  public record WorkflowUpdateStep(List<string> Packages) : WorkflowBaseStep;

  private class TempWorkdir : IDisposable {
    private readonly string _originalDir = Directory.GetCurrentDirectory();
    private readonly string _tempDir = Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString());

    public TempWorkdir() {
      Directory.CreateDirectory(_tempDir);

      Directory.SetCurrentDirectory(_tempDir);
    }

    public void Dispose() {
      Directory.SetCurrentDirectory(_originalDir);

      try {
        Directory.Delete(_tempDir, recursive: true);
      }
      catch {
        // Ignore any exceptions during cleanup
      }
    }
  }

  public static TheoryData<List<string>> Install_OnWinX64_DoesNotThrowData {
    get {
      TheoryData<List<string>> data = new();
      data.Add(new List<string> { "github.com/LiteLDev/MoreDimensions@0.13.0" });
      data.Add(new List<string> { "github.com/LiteLDev/LeviLamina@1.9.7", "github.com/LiteLDev/LegacyScriptEngine@0.17.5" });
      data.Add(new List<string> { "github.com/LiteLDev/LeviLamina@1.9.9" });
      data.Add(new List<string> { "github.com/LiteLDev/LeviLamina@1.9.9", "github.com/LiteLDev/LegacyScriptEngine@0.17.13" });
      data.Add(new List<string> { "github.com/LiteLDev/LeviLamina@1.9.7", "github.com/LiteLDev/LegacyScriptEngine@0.17.5", "github.com/LiteLDev/MoreDimensions@0.13.0" });
      return data;
    }
  }

  [WinX64Theory]
  [MemberData(nameof(Install_OnWinX64_DoesNotThrowData))]
  public async Task Install_OnWinX64_DoesNotThrow(List<string> packages) {
    IUserInteraction userInteraction = CreateMockUserInteraction();

    using TempWorkdir _ = new();

    LipClient lipClient = CreateClient(userInteraction);

    // lip install sets up the game only for a modpack, so the test sets up the game with the
    // LeviLamina of the packages first (prot/lip-install.1.scd, "The game and the loader").
    await SetUp(lipClient, packages);
    if (WithoutLoader(packages) is { Count: > 0 } mods) {
      await lipClient.Install(mods, dryRun: false, noHooks: true);
    }
  }

  public static TheoryData<(List<WorkflowBaseStep> Steps, List<string> FinalExplicitPackages)> ComplexWorkflow_OnWinX64_DoesNotThrowData =>
  [
    (
      [
        new WorkflowInstallStep(["github.com/LiteLDev/LeviLamina@1.9.7", "github.com/LiteLDev/LegacyScriptEngine@0.17.5"]),
        new WorkflowUninstallStep(["github.com/LiteLDev/LegacyScriptEngine"]),
        new WorkflowInstallStep(["github.com/LiteLDev/MoreDimensions@0.13.0"]),
        new WorkflowInstallStep(["github.com/LiteLDev/LegacyScriptEngine@0.17.5"]),
      ],
      [
        "github.com/LiteLDev/LeviLamina@1.9.7",
        "github.com/LiteLDev/MoreDimensions@0.13.0",
        "github.com/LiteLDev/LegacyScriptEngine@0.17.5"
      ]
    ),
    (
      [
        new WorkflowInstallStep(["github.com/LiteLDev/LeviLamina@1.9.7"]),
        new WorkflowInstallStep(["github.com/LiteLDev/LegacyMoney@0.17.0"]),
        new WorkflowInstallStep(["github.com/LiteLDev/LegacyScriptEngine@0.17.5"]),
        new WorkflowUninstallStep(["github.com/LiteLDev/LegacyMoney"]),
      ],
      [
        "github.com/LiteLDev/LeviLamina@1.9.7",
        "github.com/LiteLDev/LegacyScriptEngine@0.17.5"
      ]
    ),
    (
      [
        new WorkflowInstallStep(["github.com/LiteLDev/LeviLamina@1.9.7"]),
        new WorkflowInstallStep(["github.com/LiteLDev/LegacyScriptEngine@0.17.5"]),
        new WorkflowInstallStep(["github.com/LiteLDev/LegacyMoney@0.17.0"]),
        new WorkflowUninstallStep(["github.com/LiteLDev/LegacyMoney"]),
      ],
      [
        "github.com/LiteLDev/LeviLamina@1.9.7",
        "github.com/LiteLDev/LegacyScriptEngine@0.17.5"
      ]
    )
  ];

  [WinX64Theory]
  [MemberData(nameof(ComplexWorkflow_OnWinX64_DoesNotThrowData))]
  public async Task ComplexWorkflow_OnWinX64_DoesNotThrow((List<WorkflowBaseStep> Steps, List<string> FinalExplicitPackages) testCase) {
    IUserInteraction userInteraction = CreateMockUserInteraction();

    using TempWorkdir _ = new();

    LipClient lipClient = CreateClient(userInteraction);
    await SetUp(lipClient, testCase.FinalExplicitPackages);

    foreach (var step in testCase.Steps) {
      switch (step) {
        case WorkflowInstallStep installStep:
          if (WithoutLoader(installStep.Packages) is { Count: > 0 } mods) {
            await lipClient.Install(mods, dryRun: false, noHooks: true);
          }
          break;

        case WorkflowUninstallStep uninstallStep:
          await lipClient.Uninstall(uninstallStep.Packages, dryRun: false, noHooks: true);
          break;

        case WorkflowUpdateStep updateStep:
          await lipClient.Update(updateStep.Packages, dryRun: false, noHooks: true);
          break;

        default:
          throw new NotSupportedException("Unknown workflow step type");
      }
    }

    (IEnumerable<string>? explicitPackages, var _) = await lipClient.List();

    Assert.NotNull(explicitPackages);
    // The game that the setup installed is explicitly installed too.
    Assert.Equal(
        testCase.FinalExplicitPackages.Order(),
        explicitPackages
            .Where(p => !p.StartsWith("github.com/LiteLDev/minecraft", StringComparison.Ordinal)
                && !p.StartsWith("github.com/LiteLDev/bds", StringComparison.Ordinal))
            .Order());
  }

  /// A client whose host installs no game, but reports the game it was asked to install, and
  /// lets every operation install the game. With no server installed, the hook commands, which
  /// need it, are not run (--no-hooks).
  private static LipClient CreateClient(IUserInteraction userInteraction) =>
      LipClient.Create(
          new System.IO.Abstractions.FileSystem(), userInteraction,
          new HostServices(new Lip.Sdk.Tests.ShellCommandRunner()) {
            GameProvider = new RecordingGameProvider(),
            Confirmer = new AgreeingConfirmer(),
          });

  /// The packages but LeviLamina, which the setup installed.
  private static List<string> WithoutLoader(IEnumerable<string> packages) =>
      [.. packages.Where(p => !p.StartsWith("github.com/LiteLDev/LeviLamina@", StringComparison.Ordinal))];

  /// Sets up the game with LeviLamina of the version among packages, or 1.9.7.
  private static Task SetUp(LipClient lipClient, IEnumerable<string> packages) {
    string loader = packages
        .Select(p => p.Split('@'))
        .FirstOrDefault(p => p[0] == "github.com/LiteLDev/LeviLamina")?[1] ?? "1.9.7";
    return lipClient.Setup(
        new SetupRequest(null, GameBuild.Windows, Loader: true, SemVersion.Parse(loader)),
        dryRun: false, acceptEula: true, noHooks: true);
  }

  private sealed class RecordingGameProvider : IGameProvider {
    private readonly Dictionary<string, GameVersion> _installed = [];

    public Task<GameVersion?> InstalledAsync(
        string workspace, CancellationToken cancellationToken) =>
        Task.FromResult(_installed.TryGetValue(workspace, out GameVersion? game) ? game : null);

    public Task InstallAsync(
        string workspace, GameVersion version, string build, IProgress<Progress>? progress,
        CancellationToken cancellationToken) {
      _installed[workspace] = version with { BuildHint = build };
      return Task.CompletedTask;
    }
  }

  private sealed class AgreeingConfirmer : IConfirmer {
    public Task<bool> ConfirmHooksAsync(
        IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken) =>
        Task.FromResult(true);

    public Task<bool> ConfirmGameAsync(
        GameVersion? current, GameVersion wanted, CancellationToken cancellationToken) =>
        Task.FromResult(true);
  }

  private static IUserInteraction CreateMockUserInteraction() {
    Mock<IUserInteraction> mock = new();

    mock.Setup(u => u.PrintInfo(It.IsAny<string>())).Returns(Task.CompletedTask);
    mock.Setup(u => u.PrintWarning(It.IsAny<string>())).Returns(Task.CompletedTask);
    mock.Setup(u => u.PrintError(It.IsAny<string>())).Returns(Task.CompletedTask);
    mock.Setup(u => u.RunWithProgress(It.IsAny<string>(), It.IsAny<Func<IProgress<double>, Task>>()))
        .Returns((string _, Func<IProgress<double>, Task> action) =>
            action(new Progress<double>()));

    return mock.Object;
  }
}
