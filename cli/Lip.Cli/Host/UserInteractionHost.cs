using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;

using GameVersion = Lip.Sdk.Versions.GameVersion;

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

/// When lip agrees that an operation changes the game (prot/lip-workspace.7.scd, "The game").
public enum GameConsent {
  /// Never: an installation or an update that is not a setup.
  Never,

  /// When the user accepts the license of the game (prot/lip-setup.1.scd, "The license"): a
  /// setup.
  License,

  /// Without asking: the setup that lip update carries out (prot/lip-update.1.scd, "Updating a
  /// pack").
  Always,
}

/// Asks the user through the user interaction of lip (IConfirmer). Whether to run the hook
/// commands of packages (prot/lip-workspace.7.scd, "Confirming hook commands"): the SDK asks
/// whenever the operation runs hook commands, with the packages that need a confirmation, whose
/// list it has written; with AssumeYes (-y, --yes), when none needs one, or when lip cannot ask,
/// the answer is yes. Whatever the answer, lip then prepares the system right there, before the
/// operation changes the workspace (prot/lip-workspace.7.scd, "Carrying out an operation", step 4), with
/// systemPreparer for the workspace whose root workspaceRoot gives, whose platform is that of
/// every workspace of lip, a Windows platform; a failure there fails the operation early, with
/// SystemDependencyException. Whether the operation may change the game: as Game says; for a
/// setup, the question of the license of the game, which AcceptEula (--accept-eula) answers, and
/// which is no when lip cannot ask (prot/lip-sdk.3.scd, "Unattended hosts").
public sealed class UserInteractionConfirmer(
    IUserInteraction userInteraction,
    ISystemPreparer? systemPreparer = null,
    Func<string>? workspaceRoot = null) : IConfirmer {
  /// What prepares the system for the hook commands, and for lip run (ServerRun), or null when
  /// nothing does.
  public ISystemPreparer? SystemPreparer { get; } = systemPreparer;

  /// --accept-rosetta-license: the user accepts the license of Rosetta 2, for preparing the system.
  public bool AcceptRosettaLicense { get; set; }

  /// -y, --yes: lip runs the hook commands without asking. It answers no other question.
  public bool AssumeYes { get; set; }

  /// When lip agrees to change the game.
  public GameConsent Game { get; set; }

  /// --accept-eula: the user accepts the license of the game.
  public bool AcceptEula { get; set; }

  public async Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken) {
    bool yes = true;
    if (packages.Count > 0 && !AssumeYes) {
      try {
        // A user interaction that returns no answer cannot ask.
        string? answer = await userInteraction.Ask("yes to run these hook commands");
        yes = answer is null || GameSetup.IsYes(answer);
      }
      catch (CannotAskException) {
        // Without a terminal, lip follows run_hooks, which is true here.
        RunTrace.Write("workspace", "cannot ask about the hook commands; running them");
      }
    }

    // The SDK asks only when the operation may run hook commands; whatever the answer, other
    // packages' may still run, and preparing is no change of the workspace.
    if (SystemPreparer is not null && workspaceRoot is not null) {
      await SystemPreparer.Prepare(
          McmodService.Platform, workspaceRoot(), AcceptRosettaLicense, cancellationToken);
    }

    return yes;
  }

  public async Task<bool> ConfirmGameAsync(
      GameVersion? current, GameVersion wanted, CancellationToken cancellationToken) {
    RunTrace.Write("workspace", $"the operation changes the game from {current?.Build ?? "none"}"
        + $" to {wanted.Build}; lip agrees {Game}");
    switch (Game) {
      case GameConsent.Always:
        return true;
      case GameConsent.License when AcceptEula:
        return true;
      case GameConsent.License:
        break;
      default:
        return false;
    }

    await userInteraction.PrintInfo(
        "The Minecraft server is available under the Minecraft End User License Agreement"
        + $" ({GameSetup.EulaUrl}) and the Microsoft Privacy Policy"
        + $" ({GameSetup.PrivacyPolicyUrl}). Read them before you go on.");
    try {
      // A user interaction that returns no answer cannot ask.
      string? answer = await userInteraction.Ask(
          "yes to accept the Minecraft EULA and the Privacy Policy");
      return answer is not null && GameSetup.IsYes(answer);
    }
    catch (CannotAskException) {
      // The license is never accepted on nobody's behalf.
      RunTrace.Write("workspace", "cannot ask for the license of the game; not changing the game");
      return false;
    }
  }
}
