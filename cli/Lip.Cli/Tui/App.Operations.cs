using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk.Engine;

namespace Lip.Cli.Tui;

/// The commands that the interface carries out: one at a time, in the background, with their
/// progress, their plan, their result or their failure shown in dialogs.
public sealed partial class App {
  private const string WarningMark = "⚠ ";
  private const string DryRunMark = "Dry run:";

  private Operation? _operation;
  private readonly HashSet<TaskCompletionSource<string>> _openQuestions = [];
  private bool _questionsEnded;

  internal bool RunOperation(
      string title,
      Func<CancellationToken, Task> action,
      Action<Operation>? succeeded,
      bool cancellable,
      Func<Exception, bool>? failed = null,
      Action? failureClosed = null) {
    if (_operation is not null) {
      return false;
    }

    Operation operation = new(title, cancellable);
    ProgressDialog dialog = new(operation);
    _operation = operation;
    Show(dialog);
    _ = Task.Run(async () => {
      Exception? failure = null;
      try {
        await action(operation.Cancel.Token);
      }
      catch (Exception ex) {
        failure = ex;
      }

      Post(() => {
        Close(dialog);
        _operation = null;
        if (failure is null) {
          succeeded?.Invoke(operation);
        } else if (failed?.Invoke(failure) != true) {
          ShowFailure(
              title, failure, operation.Cancel.IsCancellationRequested, operation.Log,
              failureClosed);
        }
      });
    });
    return true;
  }

  internal void Background<T>(
      Func<Task<T>> work, Action<T> done, Action<Exception>? failed, bool anyWorkspace) {
    LipWorkspace client = _client;
    _ = Task.Run(async () => {
      try {
        T result = await work();
        Post(() => {
          if (anyWorkspace || client == _client) {
            done(result);
          }
        });
      }
      catch (Exception ex) {
        Post(() => {
          if (!anyWorkspace && client != _client) {
            return;
          }

          if (failed is not null) {
            failed(ex);
          } else {
            Toast(ex.Message, ToastKind.Bad);
          }
        });
      }
    });
  }

  internal void ShowFailure(
      string title, Exception exception, bool cancelled, IReadOnlyList<StyledLine> log,
      Action? closed = null) {
    Failure failure = _describeFailure(exception, ["(interface)", title], cancelled, _workspace);
    List<StyledLine> lines = [.. log.TakeLast(200)];
    if (lines.Count > 0) {
      lines.Add(new StyledLine());
    }

    if (failure.Cancelled) {
      lines.Add(new StyledLine(CommonText.Cancelled));
      Show(new ConfirmDialog(
          $"{title} · {CommonText.CancelledWord}", lines, [CommonText.Close],
          _ => closed?.Invoke(), fromEnd: true));
      return;
    }

    string mark = CommonText.Error + ": ";
    foreach (string line in failure.Summary.Split('\n')) {
      lines.Add(new StyledLine().Add(mark, Theme.Bad).Add(line.TrimEnd('\r')));
      mark = new string(' ', TextWidth.Of(mark));
    }

    foreach (string hint in failure.Hints) {
      lines.Add(new StyledLine().Add(CommonText.HintWord + ": ", Theme.Warning).Add(hint));
    }

    lines.Add(new StyledLine());
    lines.Add(failure.ReportPath is { } path
        ? new StyledLine().Add(CommonText.FullReport + ": ", Theme.Muted)
            .Add(_workspaces.FileSystem.Path.Join(_workspace, path), Theme.Accent)
        : new StyledLine($"{CommonText.NoReport}: {failure.ReportError}", Theme.Muted));
    Show(new ConfirmDialog(
        $"{title} · {CommonText.Failed}", lines, [CommonText.Close], _ => closed?.Invoke(),
        border: Theme.Bad, fromEnd: true));
  }

  internal void ShowResult(string title, Operation operation, string done) {
    List<StyledLine> lines = [.. operation.Log, new StyledLine("✓ " + done, Theme.Good)];
    Show(new ConfirmDialog(title, lines, [CommonText.Ok], fromEnd: true));
  }

  /// A workspace operation: plans via Engine.PlanAsync / Engine.PlanSetupAsync, shows the plan
  /// and asks for the Minecraft EULA whenever PlannedPackage.Game != null (zero text matching on
  /// log lines), then applies using the same Engine instance.
  internal void PlanAndRun(
      string title,
      Func<OperationRun, Task<PlanOutcome>> operation,
      Action? done,
      LipWorkspace? targetWorkspace,
      Action? notApplied = null) {
    if (RefuseWhileServerRuns(title)) {
      return;
    }

    LipWorkspace client = targetWorkspace ?? _client;
    string workspace = client.WorkspaceRoot;
    void RequireStopped() {
      if (ServerRunsNow(workspace)) {
        throw new ServerRunsException();
      }
    }

    bool ServerRuns(Exception failure) {
      if (failure is not ServerRunsException) {
        return false;
      }

      if (_servers.Find(workspace)?.Running != true) {
        _serverLocksHeld.Add(workspace);
      }

      ShowServerRuns(title, notApplied);
      return true;
    }

    Engine? sharedEngine = null;
    PlanOutcome? planned = null;
    RunOperation($"{CommonText.Preview} · {title}", async token => {
      RequireStopped();
      sharedEngine = await client.CreateFreshEngineAsync(token);
      planned = await operation(new OperationRun(sharedEngine, DryRun: true, AcceptEula: false, token));
    }, plan => {
      List<StyledLine> lines = [.. plan.Log.Select(PlanLine)];
      if (planned is not { HasChanges: true }) {
        lines.Add(new StyledLine(CommonText.NothingWouldChange, Theme.Muted));
        Show(new ConfirmDialog(title, lines, [CommonText.Close], fromEnd: true));
        return;
      }

      if (lines.Count == 0) {
        foreach (PlannedPackage pkg in planned.Packages) {
          lines.Add(new StyledLine(
              $"{pkg.Action}: {GameSetup.Abbreviate(pkg.Identity)} {pkg.Version}", Theme.Strong));
        }
      }

      if (planned.LeftOut.Count > 0) {
        lines.Add(new StyledLine(
            WarningMark + "Will uninstall incompatible packages: "
            + string.Join(", ", planned.LeftOut.Select(GameSetup.Abbreviate)),
            Theme.Warning with { Bold = true }));
      }

      if (planned.OnlyStateFile) {
        lines.Add(new StyledLine(CommonText.OnlyRecordChanges, Theme.Muted));
      }

      // Check PlannedPackage.Game != null directly (no text matching on log lines).
      bool asksForLicense = planned.NeedsGameInstall;
      void Run(bool acceptEula) =>
          RunOperation(title, async token => {
            RequireStopped();
            Engine engine = sharedEngine ?? await client.CreateFreshEngineAsync(token);
            await operation(new OperationRun(engine, DryRun: false, acceptEula, token));
          }, result => {
            WorkspaceChanged();
            HashSet<string> said = [.. plan.Log.Select(line => line.PlainText)];
            result.Log.RemoveAll(line => Repeats(said, line));
            ShowResult(title, result, CommonText.Done);
            done?.Invoke();
          }, cancellable: true, ServerRuns, notApplied);

      Show(new ConfirmDialog(
          title, lines, [CommonText.Apply, CommonText.Cancel], choice => {
            if (choice != 0) {
              notApplied?.Invoke();
              return;
            }

            if (!asksForLicense) {
              Run(acceptEula: false);
              return;
            }

            Show(new ConfirmDialog(
                CommonText.EulaTitle,
                [
                  new StyledLine(CommonText.EulaIntro),
                  new StyledLine(),
                  new StyledLine(GameSetup.EulaUrl, Theme.Accent),
                  new StyledLine(GameSetup.PrivacyPolicyUrl, Theme.Accent),
                  new StyledLine(),
                  new StyledLine(CommonText.EulaQuestion),
                ],
                [CommonText.Accept, CommonText.Decline],
                answer => {
                  if (answer == 0) {
                    Run(acceptEula: true);
                  } else {
                    notApplied?.Invoke();
                  }
                }));
          }));
    }, cancellable: true, ServerRuns, notApplied);
  }

  private static StyledLine PlanLine(StyledLine line) {
    string text = line.PlainText;
    return text.StartsWith(WarningMark, StringComparison.Ordinal)
        ? new StyledLine(text, Theme.Warning with { Bold = true })
        : text.StartsWith(DryRunMark, StringComparison.Ordinal)
            ? new StyledLine(text, Theme.Strong)
            : line;
  }

  private static bool Repeats(HashSet<string> plan, StyledLine line) {
    string text = line.PlainText;
    return line.Spans.Count == 1 && line.Spans[0].Style == default(Style)
        && text.Trim().Length > 0 && plan.Contains(text);
  }

  private sealed class ServerRunsException : Exception;

  private void AddMessage(string message, string mark, Style style, ToastKind kind) {
    if (_operation is { } operation) {
      foreach (string line in message.Split('\n')) {
        operation.Log.Add(new StyledLine(mark + line.TrimEnd('\r'), style));
        mark = "  ";
      }
    } else if (kind != ToastKind.Info
        || _toast is not { Kind: ToastKind.Bad or ToastKind.Warning }) {
      Toast(mark + message, kind);
    }
  }

  private void AddHookLine(StyledLine line, bool transient) {
    if (_operation is not { } operation) {
      return;
    }

    if (operation.TransientLine is { } last && operation.Log.Count > 0
        && ReferenceEquals(operation.Log[^1], last)) {
      operation.Log[^1] = line;
    } else {
      operation.Log.Add(line);
    }

    operation.TransientLine = transient ? line : null;
  }

  private Task<string> AskInDialog(string question, Action? dismissed) {
    RunTrace.Write("ask", question);
    TaskCompletionSource<string> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    lock (_openQuestions) {
      if (_questionsEnded) {
        throw new CannotAskException(
            $"lip needs {question}, but cannot ask for it: the interface was quit.",
            HostErrorCodes.CannotAsk);
      }

      _openQuestions.Add(answer);
    }

    Post(() => Show(new PromptDialog(
        CommonText.Question, [new PromptField(question)],
        values => answer.TrySetResult(values[0]),
        () => {
          dismissed?.Invoke();
          answer.TrySetException(
              new OperationCanceledException("The question was not answered."));
        })));
    _ = answer.Task.ContinueWith(
        _ => {
          lock (_openQuestions) {
            _openQuestions.Remove(answer);
          }
        },
        CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously,
        TaskScheduler.Default);
    return answer.Task;
  }

  private void EndQuestions() {
    List<TaskCompletionSource<string>> open;
    lock (_openQuestions) {
      _questionsEnded = true;
      open = [.. _openQuestions];
      _openQuestions.Clear();
    }

    foreach (TaskCompletionSource<string> answer in open) {
      answer.TrySetException(new CannotAskException(
          "lip cannot get the answer to its question: the interface was quit.",
          HostErrorCodes.CannotAsk));
    }
  }

  private sealed class ServerQuestions(App app, IUserInteraction server) : IUserInteraction {
    private string? _lastMessage;

    public Task PrintInfo(string message) {
      _lastMessage = message;
      return server.PrintInfo(message);
    }

    public Task PrintSuccess(string message) => server.PrintSuccess(message);

    public Task PrintWarning(string message) => server.PrintWarning(message);

    public Task PrintError(string message) => server.PrintError(message);

    public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) =>
        server.RunWithProgress(message, action);

    public Task<string> Ask(string question) => app.AskInDialog(
        _lastMessage is { } message ? $"{message} Enter {question}:" : question,
        dismissed: null);
  }

  private sealed class Interaction(App app) : IUserInteraction {
    public Task PrintInfo(string message) => Print("info", message, "", default, ToastKind.Info);

    public Task PrintSuccess(string message) =>
        Print("success", message, "✓ ", Theme.Good, ToastKind.Good);

    public Task PrintWarning(string message) =>
        Print("warning", message, WarningMark, Theme.Warning, ToastKind.Warning);

    public Task PrintError(string message) =>
        Print("error", message, "✗ ", Theme.Bad, ToastKind.Bad);

    public async Task RunWithProgress(string message, Func<IProgress<double>, Task> action) {
      RunTrace.Write("progress", message);
      ProgressItem item = new(message);
      app.Post(() => app._operation?.Progress.Add(item));
      await action(new Reporter(app, item));
      app.Post(() => item.Done = true);
    }

    public Task<string> Ask(string question) =>
        app.AskInDialog(question, () => app._operation?.Cancel.Cancel());

    private Task Print(string category, string message, string mark, Style style, ToastKind kind) {
      RunTrace.Write(category, message);
      app.Post(() => {
        if (category == "warning" && app._operation is { } operation) {
          operation.Warned = true;
        }

        app.AddMessage(message, mark, style, kind);
      });
      return Task.CompletedTask;
    }

    private sealed class Reporter(App app, ProgressItem item) : IProgress<double> {
      private int _reported = -1;

      public void Report(double value) {
        int percent = (int)Math.Clamp(value, 0, 100);
        if (Interlocked.Exchange(ref _reported, percent) != percent) {
          app.Post(() => item.Percent = percent);
        }
      }
    }
  }
}
