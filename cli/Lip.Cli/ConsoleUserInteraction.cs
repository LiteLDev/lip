using System.Text;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Spectre.Console;

namespace Lip.Cli;

/// Messages on the standard error of an invocation (protocol/lip.1.scd, "Output"), written through
/// console, and questions asked on its terminal.
public class ConsoleUserInteraction(IAnsiConsole console, Invocation invocation) : IUserInteraction {
  private readonly IAnsiConsole _console = console;
  private readonly Invocation _invocation = invocation;

  public async Task PrintInfo(string message) {
    RunTrace.Write("info", message);
    _console.WriteLine(message);
  }

  public async Task PrintSuccess(string message) {
    RunTrace.Write("success", message);
    _console.MarkupLine($"[green]✓ {Markup.Escape(message)}[/]");
  }

  public async Task PrintWarning(string message) {
    RunTrace.Write("warning", message);
    _console.MarkupLine($"[#FFA500]⚠[/] [yellow]{Markup.Escape(message)}[/]");
  }

  public async Task PrintError(string message) {
    RunTrace.Write("error", message);
    _console.MarkupLine($"[bold red]✗ {Markup.Escape(message)}[/]");
  }

  public async Task<string> Ask(string question) {
    RunTrace.Write("ask", question);
    if (_invocation.IsInputRedirected || _invocation.IsErrorRedirected) {
      throw new CannotAskException(
          $"lip needs {question}, but cannot ask for it: standard input or standard error is not"
          + " a terminal.", HostErrorCodes.CannotAsk);
    }

    string prompt = $"Enter {Markup.Escape(question)}:";
    if (_invocation.InheritsStandardStreams) {
      return _console.Prompt(new TextPrompt<string>(prompt).AllowEmpty());
    }

    // The terminal of a client edits and echoes the line itself; the answer is the line it
    // passes on (protocol/lip-daemon.1.scd, "Carrying out a command").
    _console.Markup(prompt + " ");
    return await ReadLine(_invocation.OpenStandardInput())
        ?? throw new CannotAskException(
            $"lip needs {question}, but standard input ended before it was answered.",
            HostErrorCodes.CannotAsk);
  }

  /// Runs at once with other calls: their bars share one display, which Spectre.Console allows
  /// only one of at a time, and which ends when the last of them ends.
  public async Task RunWithProgress(string message, Func<IProgress<double>, Task> action) {
    RunTrace.Write("progress", message);
    Task<ProgressContext> context;
    lock (_progressGate) {
      if (_progressUsers++ == 0) {
        TaskCompletionSource<ProgressContext> started =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        _progressEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _progressDisplay = ShowProgress(_progressDisplay, started, _progressEnded.Task);
        _progressContext = started.Task;
      }

      context = _progressContext!;
    }

    try {
      ProgressTask task = (await context).AddTask(Markup.Escape(message));
      try {
        await action(task);
      }
      finally {
        task.StopTask();
      }
    }
    finally {
      Task? display = null;
      lock (_progressGate) {
        if (--_progressUsers == 0) {
          _progressEnded!.TrySetResult();
          display = _progressDisplay;
        }
      }

      if (display is not null) {
        await display;
      }
    }
  }

  private readonly Lock _progressGate = new();
  private int _progressUsers;
  private Task<ProgressContext>? _progressContext;
  private TaskCompletionSource? _progressEnded;
  private Task _progressDisplay = Task.CompletedTask;

  /// Shows the progress display once the one before it has ended, until ended completes.
  private async Task ShowProgress(
      Task previous, TaskCompletionSource<ProgressContext> started, Task ended) {
    try {
      await previous;
    }
    catch (Exception) {
      // The caller of the previous display was told why it failed.
    }

    try {
      if (_console.Profile.Height <= 0) {
        _console.Profile.Height = 24;
      }

      await _console.Progress().StartAsync(async ctx => {
        started.TrySetResult(ctx);
        await ended;
      });
    }
    catch (Exception ex) {
      started.TrySetException(ex);
      throw;
    }
  }

  /// A line of input without its line break, or null when input ends first.
  private static async Task<string?> ReadLine(Stream input) {
    List<byte> line = [];
    byte[] buffer = new byte[1];
    while (await input.ReadAsync(buffer) > 0) {
      if (buffer[0] == '\n') {
        return Encoding.UTF8.GetString([.. line]).TrimEnd('\r');
      }

      line.Add(buffer[0]);
    }

    return line.Count > 0 ? Encoding.UTF8.GetString([.. line]) : null;
  }
}
