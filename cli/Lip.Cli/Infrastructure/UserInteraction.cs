using System.Runtime.CompilerServices;
using Lip.Sdk;
using Lip.Sdk.Host;

namespace Lip.Cli.Infrastructure;

/// Thrown when lip needs an answer from the user but cannot ask for it.
public class CannotAskException(string message, string code = HostErrorCodes.CannotAsk)
    : LipException(code, message);

public interface IUserInteraction {
  Task PrintInfo(string message);
  Task PrintSuccess(string message);
  Task PrintWarning(string message);
  Task PrintError(string message);
  Task RunWithProgress(string message, Func<IProgress<double>, Task> action);

  Task ReportProgress(Progress progress, string message) =>
      ProgressBars.Report(this, progress, message);

  Task<string> Ask(string question);
}

public static class UserInteractionExtensions {
  public static async Task<string> AskValid(
      this IUserInteraction ui, string question, Func<string, string?> validate) {
    while (true) {
      string answer = (await ui.Ask(question))?.Trim()
          ?? throw new CannotAskException($"lip needs {question}, but cannot ask for it here.");
      if (validate(answer) is not string error) {
        return answer;
      }

      RunTrace.Write("ask", $"answer '{answer}' rejected: {error}");
      await ui.PrintWarning($"Invalid answer: {error}");
    }
  }
}

public sealed class SilentUserInteraction : IUserInteraction {
  public Task PrintInfo(string message) => Task.CompletedTask;

  public Task PrintSuccess(string message) => Task.CompletedTask;

  public Task PrintWarning(string message) => Task.CompletedTask;

  public Task PrintError(string message) => Task.CompletedTask;

  public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) =>
      action(new Progress<double>());

  public Task ReportProgress(Progress progress, string message) => Task.CompletedTask;

  public Task<string> Ask(string question) =>
      throw new CannotAskException($"lip needs {question}, but cannot ask for it here.");
}

internal static class ProgressBars {
  private sealed class Bar {
    public readonly TaskCompletionSource Finished =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IProgress<double>? Sink;

    public double Last;

    public Task Running = Task.CompletedTask;
  }

  private static readonly ConditionalWeakTable<IUserInteraction, Dictionary<string, Bar>> s_bars =
      [];

  public static async Task Report(IUserInteraction ui, Progress progress, string message) {
    double pct = progress.Total > 0
        ? Math.Clamp(100.0 * progress.Current / progress.Total, 0, 100)
        : progress.Done ? 100 : 0;
    Dictionary<string, Bar> bars = s_bars.GetOrCreateValue(ui);
    Bar? bar;
    bool started = false;
    lock (bars) {
      if (!bars.TryGetValue(progress.Id, out bar)) {
        if (progress.Done) {
          return;
        }

        bar = new Bar { Last = pct };
        bars[progress.Id] = bar;
        started = true;
      } else if (progress.Done) {
        _ = bars.Remove(progress.Id);
      }
    }

    if (started) {
      Bar shown = bar;
      shown.Running = ui.RunWithProgress(message, async sink => {
        lock (shown) {
          shown.Sink = sink;
          sink.Report(shown.Last);
        }

        await shown.Finished.Task;
      });
      return;
    }

    lock (bar) {
      bar.Last = progress.Done ? pct : Math.Max(bar.Last, pct);
      bar.Sink?.Report(bar.Last);
    }

    if (progress.Done) {
      bar.Finished.TrySetResult();
      try {
        await bar.Running;
      }
      catch (Exception ex) when (ex is not OperationCanceledException) {
        RunTrace.Write("progress", $"cannot show '{message}': {ex.Message}");
      }
    }
  }
}
