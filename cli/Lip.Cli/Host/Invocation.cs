using System.Collections;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod.Install;

namespace Lip.Cli.Host;

/// The invocation of lip that a command is carried out for: its working directory, environment
/// variables, standard streams and process ID, and what asks its operations to stop, to detach
/// or to cancel. It is the process itself, unless the program carries the command out for
/// another one, as the daemon of the lip CLI does for a client (prot/lip-daemon.1.scd, "Carrying
/// out a command"), in which case everything here is the client's. Current flows with the
/// asynchronous work of the command, so that the commands of several clients run side by side in
/// one process. How the signals of a process map to stopping, detaching and cancelling is the
/// program's to decide (RequestStop, RequestDetach, RequestCancellation).
public sealed class Invocation {
  private static readonly AsyncLocal<Invocation?> s_current = new();

  private readonly object _gate = new();
  private readonly List<Action> _stopListeners = [];
  private readonly List<Action> _detachListeners = [];
  private readonly CancellationTokenSource _cancellation = new();
  private readonly string? _workingDirectory;
  private readonly IReadOnlyDictionary<string, string>? _environment;
  private bool _abandoned;

  /// A client's invocation (prot/lip-daemon.1.scd): workingDirectory is absolute, and environment
  /// holds every environment variable of the client.
  public Invocation(string workingDirectory, IReadOnlyDictionary<string, string> environment) {
    _workingDirectory = workingDirectory;
    _environment = environment;
    Environment = new LipEnvironment(this);
  }

  private Invocation() {
    Environment = new LipEnvironment(this);
  }

  /// The invocation of this process.
  public static Invocation Process { get; } = new() {
    ProcessId = System.Environment.ProcessId,
    IsInputRedirected = Console.IsInputRedirected,
    IsOutputRedirected = Console.IsOutputRedirected,
    IsErrorRedirected = Console.IsErrorRedirected,
    InputIsConsole = OperatingSystem.IsWindows() && !Console.IsInputRedirected,
    OpenStandardInput = Console.OpenStandardInput,
    OpenStandardOutput = Console.OpenStandardOutput,
    OpenStandardError = Console.OpenStandardError,
    InheritsStandardStreams = true,
    Trace = RunTrace.Process,
  };

  /// The invocation that the running command is carried out for.
  public static Invocation Current => s_current.Value ?? Process;

  /// Makes invocation the current one for the rest of the calling asynchronous flow, with its
  /// environment and its trace those that the SDK reads (HostEnvironment, RunTrace).
  public static void Use(Invocation invocation) {
    s_current.Value = invocation;
    HostEnvironment.Use(invocation.Environment);
    RunTrace.Use(invocation.Trace);
  }

  /// What the SDK reads of the system for this invocation.
  public LipEnvironment Environment { get; }

  /// The absolute working directory, the workspace of the command (prot/lip.1.scd, "Working
  /// directory").
  public string WorkingDirectory => _workingDirectory ?? System.Environment.CurrentDirectory;

  /// The environment variables, or null when they are those of this process.
  public IReadOnlyDictionary<string, string>? EnvironmentVariables => _environment;

  public int ProcessId { get; init; }

  public bool IsInputRedirected { get; init; }

  public bool IsOutputRedirected { get; init; }

  public bool IsErrorRedirected { get; init; }

  /// Standard input is an interactive Windows console, a read of which may return nothing though
  /// it has not ended.
  public bool InputIsConsole { get; init; }

  /// The programs that lip runs write to the standard output and the standard error of this
  /// process itself; otherwise lip passes on what they write.
  public bool InheritsStandardStreams { get; init; }

  public required Func<Stream> OpenStandardInput { get; init; }

  public required Func<Stream> OpenStandardOutput { get; init; }

  public required Func<Stream> OpenStandardError { get; init; }

  /// Standard output as text.
  public TextWriter Out => OutWriter ?? Console.Out;

  /// Standard error as text.
  public TextWriter Error => ErrorWriter ?? Console.Error;

  public TextWriter? OutWriter { private get; init; }

  public TextWriter? ErrorWriter { private get; init; }

  /// What lip did for this invocation (RunTrace).
  public TraceLog Trace { get; private init; } = new();

  /// Cancelled when the user interrupts a workspace operation that changes the workspace, or when
  /// the command is abandoned (prot/lip-daemon.1.scd).
  public CancellationToken Cancellation => _cancellation.Token;

  public bool IsCancellationRequested => _cancellation.IsCancellationRequested;

  /// Whether an operation of this invocation changes a workspace (WorkspaceTransaction).
  public bool AnyTransactionOpen => WorkspaceTransaction.AnyOpenFor(Environment);

  public string? GetEnvironmentVariable(string name) {
    if (_environment is null) {
      return System.Environment.GetEnvironmentVariable(name);
    }

    if (_environment.TryGetValue(name, out string? value)) {
      return value;
    }

    // Windows compares the names of environment variables case-insensitively.
    return OperatingSystem.IsWindows()
        ? _environment.FirstOrDefault(
            v => string.Equals(v.Key, name, StringComparison.OrdinalIgnoreCase)).Value
        : null;
  }


  /// Gives a program the environment variables of this invocation (prot/lip-workspace.7.scd,
  /// "Running programs"); environment holds those of this process.
  public void ApplyEnvironment(IDictionary<string, string?> environment) {
    if (_environment is null) {
      return;
    }

    environment.Clear();
    foreach ((string name, string value) in _environment) {
      environment[name] = value;
    }
  }

  /// The changes that give a program, which would get the environment variables of this process,
  /// those of this invocation instead: a null value removes a variable.
  public IReadOnlyDictionary<string, string?> EnvironmentChanges() {
    Dictionary<string, string?> changes = new(StringComparer.Ordinal);
    if (_environment is null) {
      return changes;
    }

    foreach (DictionaryEntry entry in System.Environment.GetEnvironmentVariables()) {
      changes[(string)entry.Key] = null;
    }

    foreach ((string name, string value) in _environment) {
      if (OperatingSystem.IsWindows()) {
        foreach (string same in changes.Keys
            .Where(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)).ToList()) {
          changes.Remove(same);
        }
      }

      changes[name] = value;
    }

    return changes;
  }

  /// Listens for lip being asked to stop (prot/lip-run.1.scd, "Stopping"; RequestStop): calls
  /// stop each time, until the returned registration is disposed. A StopListener.
  /// When the command was abandoned before, stop is called at once, unless a detach listener is
  /// registered (ListenForDetach).
  public IDisposable ListenForStop(Action stop) {
    bool abandoned;
    lock (_gate) {
      _stopListeners.Add(stop);
      abandoned = _abandoned && _detachListeners.Count == 0;
    }

    if (abandoned) {
      stop();
    }

    return new Registration(this, _stopListeners, stop);
  }

  /// Listens for the client detaching from a managed server (prot/lip-run.1.scd, "Attaching"):
  /// until the returned registration is disposed, a request to detach (RequestDetach; for the
  /// lip CLI, SIGHUP and SIGTERM) and the command being abandoned call detach, and ask lip to
  /// stop no more. When the command was abandoned before, detach is called at once.
  public IDisposable ListenForDetach(Action detach) {
    bool abandoned;
    lock (_gate) {
      _detachListeners.Add(detach);
      abandoned = _abandoned;
    }

    if (abandoned) {
      detach();
    }

    return new Registration(this, _detachListeners, detach);
  }

  /// Asks the operations of this invocation to detach (ListenForDetach): calls every detach
  /// listener, once reason is written to the run trace; false when none is registered, and
  /// nothing is done.
  public bool RequestDetach(string reason) {
    Action[] detachers;
    lock (_gate) {
      detachers = [.. _detachListeners];
    }

    if (detachers.Length == 0) {
      return false;
    }

    RunTrace.Write("run", reason);
    foreach (Action detach in detachers) {
      detach();
    }

    return true;
  }

  /// Asks the operations of this invocation to stop (ListenForStop): calls every stop listener,
  /// once reason is written to the run trace; false when none is registered, and nothing is
  /// done.
  public bool RequestStop(string reason) {
    Action[] listeners;
    lock (_gate) {
      listeners = [.. _stopListeners];
    }

    if (listeners.Length == 0) {
      return false;
    }

    RunTrace.Write("run", reason);
    foreach (Action stop in listeners) {
      stop();
    }

    return true;
  }

  /// Cancels the operations of this invocation (Cancellation), calling announce first, while no
  /// other request to cancel can; false when they were cancelled before, and nothing is done.
  public bool RequestCancellation(Action? announce = null) {
    lock (_gate) {
      if (_cancellation.IsCancellationRequested) {
        return false;
      }

      announce?.Invoke();
    }

    _cancellation.Cancel();
    return true;
  }

  /// The command is abandoned (prot/lip-daemon.1.scd, "Carrying out a command"): a client
  /// attached to a managed server detaches, the server of lip run is asked to stop, and anything
  /// else is cancelled.
  public void Abandon() {
    Action[] listeners;
    Action[] detachers;
    lock (_gate) {
      _abandoned = true;
      listeners = [.. _stopListeners];
      detachers = [.. _detachListeners];
    }

    if (detachers.Length > 0) {
      RunTrace.Write("run", "Detached: the client ended");
      foreach (Action detach in detachers) {
        detach();
      }

      return;
    }

    if (listeners.Length > 0) {
      RunTrace.Write("run", "Asked to stop: the client ended");
      foreach (Action stop in listeners) {
        stop();
      }

      return;
    }

    _cancellation.Cancel();
  }

  private sealed class Registration(Invocation invocation, List<Action> listeners, Action listener)
      : IDisposable {
    public void Dispose() {
      lock (invocation._gate) {
        listeners.Remove(listener);
      }
    }
  }
}
