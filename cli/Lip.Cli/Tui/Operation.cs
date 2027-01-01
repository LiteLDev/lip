
namespace Lip.Cli.Tui;

/// Planned changes of a workspace operation for preview in AppContext.PlanAndRun.
public sealed record PlanOutcome(
    IReadOnlyList<PlannedPackage> Packages,
    IReadOnlyList<string> LeftOut) {
  public bool HasChanges => Packages.Count > 0;

  public bool OnlyStateFile => HasChanges && Packages.All(p => p.Action == "mark");

  public bool NeedsGameInstall => Packages.Any(p => p.Game is not null);

  public static PlanOutcome Of(IReadOnlyList<PlannedPackage> packages) => new(packages, []);

  public static PlanOutcome Of(SetupPlan plan) => new(plan.Packages, plan.LeftOut);

  public static PlanOutcome Empty { get; } = new([], []);
}

/// One carrying out of a workspace operation by AppContext.PlanAndRun: first as a dry run,
/// then, once the user applied its plan, for real, with the same LipClient so that what the plan read of the
/// network is reused without duplicate fetches.
public sealed record OperationRun(
    LipClient Lip, string Workspace, bool DryRun, bool AcceptEula, CancellationToken Token);

/// Something a command downloads.
public sealed class ProgressItem(string label) {
  public string Label { get; } = label;
  public int Percent { get; set; }
  public bool Done { get; set; }
}

/// A command that runs, with what it told the user so far. Read and written on the thread of
/// the interface only.
public sealed class Operation(string title, bool cancellable) {
  public string Title { get; } = title;

  public bool Cancellable { get; } = cancellable;

  public List<StyledLine> Log { get; } = [];

  public List<ProgressItem> Progress { get; } = [];

  public CancellationTokenSource Cancel { get; } = new();

  public bool Warned { get; set; }

  internal StyledLine? TransientLine { get; set; }
}

/// The daemon of lip, as lip daemon status finds it (protocol/lip-daemon.1.scd, "Commands").
public sealed record DaemonState(string Version, int ProcessId, int Commands);

/// What a message in the bottom bar is about.
public enum ToastKind {
  Info,
  Good,
  Warning,
  Bad,
}
