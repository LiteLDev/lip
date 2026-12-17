using System.Runtime.CompilerServices;
using Lip.Sdk.Host;

namespace Lip.Sdk.Infrastructure;

/// Thrown when lip needs an answer from the user but cannot ask for it. A host that throws it
/// from its IUserInteraction gives its own code (lip-sdk(3), "Errors": a failure of the host's
/// own interfaces keeps the host's code); the SDK's own throws have ERR_PKG_OPERATION_FAILED.
internal class CannotAskException(string message, string code = ErrorCodes.PkgOperationFailed)
    : LipException(code, message);

internal interface IUserInteraction {
  Task PrintInfo(string message);
  Task PrintSuccess(string message);
  Task PrintWarning(string message);
  Task PrintError(string message);
  Task RunWithProgress(string message, Func<IProgress<double>, Task> action);

  /// Reports one progress update (lip-sdk(3), "Progress"); the SDK reports its progress so. The
  /// task completes once the update is shown; for the update that is Done, once its bar is gone.
  /// message describes the bar in English, e.g. "Downloading &lt;url&gt;", for a host that shows
  /// it. By default, each bar is shown through RunWithProgress, as message, with its percentage.
  Task ReportProgress(Progress progress, string message) =>
      ProgressBars.Report(this, progress, message);

  /// Asks the user for a value and returns the answer. Throws CannotAskException when the user
  /// cannot be asked (e.g. standard input is not a terminal).
  Task<string> Ask(string question);
}

internal static class UserInteractionExtensions {
  /// Asks until the answer is valid (validate returns null) and returns the trimmed answer.
  /// Throws CannotAskException when the user cannot be asked.
  public static async Task<string> AskValid(
      this IUserInteraction ui, string question, Func<string, string?> validate) {
    while (true) {
      // A user interaction that returns no answer cannot ask.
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

/// A user interaction that shows nothing and cannot ask: for what runs in the background, such
/// as the cache of the catalogue.
internal sealed class SilentUserInteraction : IUserInteraction {
  public Task PrintInfo(string message) => Task.CompletedTask;

  public Task PrintSuccess(string message) => Task.CompletedTask;

  public Task PrintWarning(string message) => Task.CompletedTask;

  public Task PrintError(string message) => Task.CompletedTask;

  public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) =>
      action(new Progress<double>());

  public Task ReportProgress(Progress progress, string message) => Task.CompletedTask;

  public Task<string> Ask(string question) =>
      throw new CannotAskException($"Needs {question}, but cannot ask for it here.");
}

internal sealed class ReporterUserInteraction(IReporter? reporter) : IUserInteraction {
  public Task PrintInfo(string message) {
    reporter?.Info(message);
    return Task.CompletedTask;
  }

  public Task PrintSuccess(string message) {
    reporter?.Success(message);
    return Task.CompletedTask;
  }

  public Task PrintWarning(string message) {
    reporter?.Warning(message);
    return Task.CompletedTask;
  }

  public Task PrintError(string message) {
    reporter?.Error(message);
    return Task.CompletedTask;
  }

  public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) {
    reporter?.Info(message);
    return action(new Progress<double>());
  }

  public Task ReportProgress(Progress progress, string message) {
    reporter?.Progress(progress);
    return Task.CompletedTask;
  }

  public Task<string> Ask(string question) =>
      throw new CannotAskException($"Needs {question}, but an SDK operation asks nobody.");
}

/// Shows the progress updates of a user interaction through its RunWithProgress: a bar from the
/// first update of an Id to the update of it that is Done.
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
    Dictionary<string, Bar> bars = s_bars.GetOrCreateValue(ui);
    Bar? bar;
    bool started = false;
    lock (bars) {
      if (!bars.TryGetValue(progress.Id, out bar)) {
        if (progress.Done) {
          // A bar that ends with its first update is not shown.
          return;
        }

        bar = new Bar { Last = progress.Percentage };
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
      // Updates of one bar may arrive out of order: it never goes back, except when done.
      bar.Last = progress.Done ? progress.Percentage : Math.Max(bar.Last, progress.Percentage);
      bar.Sink?.Report(bar.Last);
    }

    if (progress.Done) {
      bar.Finished.TrySetResult();
      try {
        await bar.Running;
      }
      catch (Exception ex) when (ex is not OperationCanceledException) {
        // A failure of showing the bar is not one of the work it measures.
        RunTrace.Write("progress", $"cannot show '{message}': {ex.Message}");
      }
    }
  }
}
