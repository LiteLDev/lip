using System.Collections;
using Lip.Cli.Infrastructure;

namespace Lip.Cli.Host;

/// The invocation of lip that a command is carried out for: its working directory, environment
/// variables, standard streams and process ID, and what asks its operations to stop, to detach
/// or to cancel.
public sealed class Invocation {
  private static readonly AsyncLocal<Invocation?> s_current = new();

  private readonly object _gate = new();
  private readonly List<Action> _stopListeners = [];
  private readonly List<Action> _detachListeners = [];
  private readonly CancellationTokenSource _cancellation = new();
  private readonly string? _workingDirectory;
  private readonly IReadOnlyDictionary<string, string>? _environment;
  private bool _abandoned;
  private int _openTransactions;

  public Invocation(string workingDirectory, IReadOnlyDictionary<string, string> environment) {
    _workingDirectory = workingDirectory;
    _environment = environment;
    Environment = new LipEnvironment(this);
  }

  private Invocation() {
    Environment = new LipEnvironment(this);
  }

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

  public static Invocation Current => s_current.Value ?? Process;

  public static void Use(Invocation invocation) {
    s_current.Value = invocation;
    RunTrace.Use(invocation.Trace);
  }

  public LipEnvironment Environment { get; }

  public string WorkingDirectory => _workingDirectory ?? System.Environment.CurrentDirectory;

  public IReadOnlyDictionary<string, string>? EnvironmentVariables => _environment;

  public int ProcessId { get; init; }

  public bool IsInputRedirected { get; init; }

  public bool IsOutputRedirected { get; init; }

  public bool IsErrorRedirected { get; init; }

  public bool InputIsConsole { get; init; }

  public bool InheritsStandardStreams { get; init; }

  public required Func<Stream> OpenStandardInput { get; init; }

  public required Func<Stream> OpenStandardOutput { get; init; }

  public required Func<Stream> OpenStandardError { get; init; }

  public TextWriter Out => OutWriter ?? Console.Out;

  public TextWriter Error => ErrorWriter ?? Console.Error;

  public TextWriter? OutWriter { private get; init; }

  public TextWriter? ErrorWriter { private get; init; }

  public TraceLog Trace { get; private init; } = new();

  public CancellationToken Cancellation => _cancellation.Token;

  public bool IsCancellationRequested => _cancellation.IsCancellationRequested;

  public bool AnyTransactionOpen => Volatile.Read(ref _openTransactions) > 0;

  internal IDisposable EnterTransaction() {
    Interlocked.Increment(ref _openTransactions);
    return new TransactionScope(this);
  }

  public string? GetEnvironmentVariable(string name) {
    if (_environment is null) {
      return System.Environment.GetEnvironmentVariable(name);
    }

    if (_environment.TryGetValue(name, out string? value)) {
      return value;
    }

    return OperatingSystem.IsWindows()
        ? _environment.FirstOrDefault(
            v => string.Equals(v.Key, name, StringComparison.OrdinalIgnoreCase)).Value
        : null;
  }

  public void ApplyEnvironment(IDictionary<string, string?> environment) {
    if (_environment is null) {
      return;
    }

    environment.Clear();
    foreach ((string name, string value) in _environment) {
      environment[name] = value;
    }
  }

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

  private sealed class TransactionScope(Invocation invocation) : IDisposable {
    private int _disposed;

    public void Dispose() {
      if (Interlocked.Exchange(ref _disposed, 1) == 0) {
        Interlocked.Decrement(ref invocation._openTransactions);
      }
    }
  }
}
