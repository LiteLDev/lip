using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;

namespace Lip.Cli.Host;

/// Tells the user what the SDK does through the user interaction of lip (IReporter).
public sealed class UserInteractionReporter(IUserInteraction userInteraction) : IReporter {
  public void Info(string message) => userInteraction.PrintInfo(message).GetAwaiter().GetResult();

  public void Success(string message) =>
      userInteraction.PrintSuccess(message).GetAwaiter().GetResult();

  public void Warning(string message) =>
      userInteraction.PrintWarning(message).GetAwaiter().GetResult();

  public void Error(string message) => userInteraction.PrintError(message).GetAwaiter().GetResult();

  /// lip shows the progress of its own tasks; that of the SDK goes to the trace.
  public void Progress(Progress progress) =>
      RunTrace.Write("progress", $"{progress.Id} {progress.Stage} {progress.Package}"
          + $" {progress.Current}/{progress.Total} {progress.Unit}"
          + (progress.Done ? " done" : ""));
}

/// Asks the user through the user interaction of lip (IConfirmer): whether to run the hook
/// commands of packages (prot/lip-workspace.7.scd, "Confirming hook commands"). The SDK asks only
/// when the operation runs hook commands, that is when run_hooks is true and --no-hooks is not
/// given; when lip cannot ask, it follows run_hooks, which is then true.
public sealed class UserInteractionConfirmer(IUserInteraction userInteraction) : IConfirmer {
  public async Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken) {
    string list = string.Join("\n", packages.Select(p =>
        string.Join("\n", [$"  {p.Identity}:", .. p.Commands.Select(c => $"    {c}")])));
    await userInteraction.PrintInfo(
        $"These packages have hook commands that you have not let run:\n{list}");
    try {
      // A user interaction that returns no answer cannot ask.
      string? answer = await userInteraction.Ask("yes to run these hook commands");
      return answer is null || GameSetup.IsYes(answer);
    }
    catch (CannotAskException) {
      RunTrace.Write("workspace", "cannot ask about the hook commands; running them");
      return true;
    }
  }
}
