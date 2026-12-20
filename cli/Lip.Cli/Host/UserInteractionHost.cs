using Lip.Cli.Infrastructure;
using Lip.Sdk.Host;
using Lip.Sdk.Versions;

namespace Lip.Cli.Host;

/// Tells the user what the SDK does through the user interaction of lip (IReporter).
public sealed class UserInteractionReporter(IUserInteraction userInteraction) : IReporter {
  private int _muted;

  /// Temporarily suppresses all user-visible messages and progress updates (used for silent
  /// preflight planning such as ConfirmLeftOutAsync while keeping the same Engine cache).
  public IDisposable Mute() {
    Interlocked.Increment(ref _muted);
    return new MuteScope(this);
  }

  private bool IsMuted => Volatile.Read(ref _muted) > 0;

  public void Info(string message) {
    if (!IsMuted) {
      userInteraction.PrintInfo(message).GetAwaiter().GetResult();
    }
  }

  public void Success(string message) {
    if (!IsMuted) {
      userInteraction.PrintSuccess(message).GetAwaiter().GetResult();
    }
  }

  public void Warning(string message) {
    if (!IsMuted) {
      userInteraction.PrintWarning(message).GetAwaiter().GetResult();
    }
  }

  public void Error(string message) {
    if (!IsMuted) {
      userInteraction.PrintError(message).GetAwaiter().GetResult();
    }
  }

  public void Progress(Progress record) {
    RunTrace.Write("progress", $"{record.Id} {record.Stage} {record.Package}"
        + $" {record.Current}/{record.Total} {record.Unit}"
        + (record.Done ? " done" : ""));
    if (!IsMuted) {
      userInteraction.ReportProgress(record, FormatProgressMessage(record)).GetAwaiter().GetResult();
    }
  }

  private sealed class MuteScope(UserInteractionReporter owner) : IDisposable {
    private int _disposed;

    public void Dispose() {
      if (Interlocked.Exchange(ref _disposed, 1) == 0) {
        Interlocked.Decrement(ref owner._muted);
      }
    }
  }

  private static string FormatProgressMessage(Progress record) {
    string stage = record.Stage switch {
      ProgressStage.Download => "Downloading",
      ProgressStage.Extract => "Extracting",
      ProgressStage.GitFetch => "Fetching",
      ProgressStage.Place => "Installing",
      ProgressStage.Remove => "Removing",
      ProgressStage.Resolve => "Resolving",
      ProgressStage.Scripts => "Running hooks",
      ProgressStage.CacheClean => "Cleaning cache",
      _ => "Working",
    };
    return record.Package is { Length: > 0 } pkg ? $"{stage} {pkg}" : stage;
  }
}

/// When lip agrees that an operation changes the game (protocol/lip-workspace.7.scd, "The game").
public enum GameConsent {
  Never,
  License,
  Always,
}

/// Asks the user through the user interaction of lip (IConfirmer).
public sealed class UserInteractionConfirmer(
    IUserInteraction userInteraction,
    ISystemPreparer? systemPreparer = null,
    Func<string>? workspaceRoot = null) : IConfirmer {
  public ISystemPreparer? SystemPreparer { get; } = systemPreparer;

  public bool AcceptRosettaLicense { get; set; }

  public bool AssumeYes { get; set; }

  public GameConsent Game { get; set; }

  public bool AcceptEula { get; set; }

  public async Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken) {
    bool yes = true;
    if (packages.Count > 0 && !AssumeYes) {
      try {
        string? answer = await userInteraction.Ask("yes to run these hook commands");
        yes = answer is null || GameSetup.IsYes(answer);
      }
      catch (CannotAskException) {
        RunTrace.Write("workspace", "cannot ask about the hook commands; running them");
      }
    }

    if (SystemPreparer is not null && workspaceRoot is not null) {
      await SystemPreparer.Prepare(
          GameSetup.ServerPlatform, workspaceRoot(), AcceptRosettaLicense, cancellationToken);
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
      string? answer = await userInteraction.Ask(
          "yes to accept the Minecraft EULA and the Privacy Policy");
      return answer is not null && GameSetup.IsYes(answer);
    }
    catch (CannotAskException) {
      RunTrace.Write("workspace", "cannot ask for the license of the game; not changing the game");
      return false;
    }
  }
}
