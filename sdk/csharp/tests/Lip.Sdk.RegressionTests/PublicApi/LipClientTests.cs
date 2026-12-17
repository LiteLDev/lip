using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.Versions;

namespace Lip.Sdk.RegressionTests.PublicApi;

public class LipClientTests {
  public record WorkflowBaseStep();
  public record WorkflowInstallStep(List<string> Packages) : WorkflowBaseStep;
  public record WorkflowUninstallStep(List<string> Packages) : WorkflowBaseStep;
  public record WorkflowUpdateStep(List<string> Packages) : WorkflowBaseStep;

  private sealed class TempWorkdir : IDisposable {
    private readonly string _originalDir = Directory.GetCurrentDirectory();
    public string Path { get; } = System.IO.Path.Join(
        System.IO.Path.GetTempPath(), Guid.NewGuid().ToString());

    public TempWorkdir() {
      Directory.CreateDirectory(Path);
      Directory.SetCurrentDirectory(Path);
    }

    public void Dispose() {
      Directory.SetCurrentDirectory(_originalDir);
      try {
        Directory.Delete(Path, recursive: true);
      }
      catch {
      }
    }
  }

  public static TheoryData<List<string>> Install_OnWinX64_DoesNotThrowData {
    get {
      TheoryData<List<string>> data = new();
      data.Add(["github.com/LiteLDev/MoreDimensions@0.13.0"]);
      data.Add(["github.com/LiteLDev/LeviLamina@1.9.7", "github.com/LiteLDev/LegacyScriptEngine@0.17.5"]);
      data.Add(["github.com/LiteLDev/LeviLamina@1.9.9"]);
      data.Add(["github.com/LiteLDev/LeviLamina@1.9.9", "github.com/LiteLDev/LegacyScriptEngine@0.17.13"]);
      data.Add(["github.com/LiteLDev/LeviLamina@1.9.7", "github.com/LiteLDev/LegacyScriptEngine@0.17.5", "github.com/LiteLDev/MoreDimensions@0.13.0"]);
      return data;
    }
  }

  [WinX64Theory]
  [MemberData(nameof(Install_OnWinX64_DoesNotThrowData))]
  public async Task Install_OnWinX64_DoesNotThrow(List<string> packages) {
    using TempWorkdir workdir = new();
    Lip.Sdk.Engine.Engine engine = CreateEngine(workdir.Path);

    await SetUp(engine, packages);
    if (WithoutLoader(packages) is { Count: > 0 } mods) {
      await engine.InstallAsync(
          mods,
          new OperationOptions(DryRun: false, IgnoreScripts: true),
          TestContext.Current.CancellationToken);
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
        "github.com/LiteLDev/LegacyScriptEngine@0.17.5",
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
        "github.com/LiteLDev/LegacyScriptEngine@0.17.5",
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
        "github.com/LiteLDev/LegacyScriptEngine@0.17.5",
      ]
    ),
  ];

  [WinX64Theory]
  [MemberData(nameof(ComplexWorkflow_OnWinX64_DoesNotThrowData))]
  public async Task ComplexWorkflow_OnWinX64_DoesNotThrow(
      (List<WorkflowBaseStep> Steps, List<string> FinalExplicitPackages) testCase) {
    using TempWorkdir workdir = new();
    Lip.Sdk.Engine.Engine engine = CreateEngine(workdir.Path);
    await SetUp(engine, testCase.FinalExplicitPackages);

    OperationOptions opts = new(DryRun: false, IgnoreScripts: true);
    foreach (WorkflowBaseStep step in testCase.Steps) {
      switch (step) {
        case WorkflowInstallStep installStep:
          if (WithoutLoader(installStep.Packages) is { Count: > 0 } mods) {
            await engine.InstallAsync(mods, opts, TestContext.Current.CancellationToken);
          }

          break;

        case WorkflowUninstallStep uninstallStep:
          await engine.UninstallAsync(
              uninstallStep.Packages, opts, TestContext.Current.CancellationToken);
          break;

        case WorkflowUpdateStep updateStep:
          await engine.UpdateAsync(
              updateStep.Packages, opts, TestContext.Current.CancellationToken);
          break;

        default:
          throw new NotSupportedException("Unknown workflow step type");
      }
    }

    InstalledList list = await engine.ListAsync(TestContext.Current.CancellationToken);
    Assert.Equal(
        testCase.FinalExplicitPackages.Order(),
        list.Explicit
            .Where(p => !p.StartsWith("github.com/LiteLDev/minecraft", StringComparison.Ordinal)
                && !p.StartsWith("github.com/LiteLDev/bds", StringComparison.Ordinal))
            .Order());
  }

  private static Lip.Sdk.Engine.Engine CreateEngine(string workspace) =>
      EngineFactory.Open(
          workspace,
          new EngineOptions("server", "win-x64"),
          new HostServices(
              Lip.Sdk.Tests.TestEnvironment.Instance,
              GameProvider: new RecordingGameProvider(),
              CommandRunner: new Lip.Sdk.Tests.ShellCommandRunner(),
              Confirmer: new AgreeingConfirmer()));

  private static List<string> WithoutLoader(IEnumerable<string> packages) =>
      [.. packages.Where(p => !p.StartsWith("github.com/LiteLDev/LeviLamina@", StringComparison.Ordinal))];

  private static Task SetUp(Lip.Sdk.Engine.Engine engine, IEnumerable<string> packages) {
    string loader = packages
        .Select(p => p.Split('@'))
        .FirstOrDefault(p => p[0] == "github.com/LiteLDev/LeviLamina")?[1] ?? "1.9.7";
    return engine.SetupAsync(
        new SetupRequest(null, "windows", Loader: true, loader, []),
        new OperationOptions(DryRun: false, IgnoreScripts: true),
        TestContext.Current.CancellationToken);
  }

  private sealed class RecordingGameProvider : IGameProvider {
    private readonly Dictionary<string, GameVersion> _installed = [];

    public Task<GameVersion?> InstalledAsync(
        string workspace, CancellationToken cancellationToken) =>
        Task.FromResult(_installed.TryGetValue(workspace, out GameVersion? game) ? game : null);

    public Task InstallAsync(
        string workspace, GameVersion version, string build, IReporter progress,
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
}
