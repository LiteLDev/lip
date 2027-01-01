using System.Globalization;
using System.Text;

namespace Lip.Sdk.Internal.Infrastructure;

/// What lip did for one invocation, in order: network requests, hook commands and their output,
/// messages shown to the user. It is kept in memory and written to the failure report when a
/// command fails (protocol/lip.1.scd), so that the report shows how lip got to the failure.
internal sealed class TraceLog {
  // Enough for the output of large hook commands; older lines are dropped first.
  private const int MaxChars = 8 * 1024 * 1024;

  private readonly object _gate = new();
  private readonly LinkedList<string> _lines = new();
  private int _chars;
  private int _dropped;

  public void Write(string category, string message) {
    string line = string.Create(
        CultureInfo.InvariantCulture,
        $"{DateTimeOffset.UtcNow:HH:mm:ss.fff} [{category}] {message}");

    lock (_gate) {
      _lines.AddLast(line);
      _chars += line.Length;
      while (_chars > MaxChars && _lines.First is { } first) {
        _chars -= first.Value.Length;
        _lines.RemoveFirst();
        _dropped++;
      }
    }
  }

  /// Every line written so far, oldest first.
  public string Dump() {
    lock (_gate) {
      StringBuilder builder = new();
      if (_dropped > 0) {
        builder.Append(CultureInfo.InvariantCulture, $"({_dropped} older lines dropped)\n");
      }
      foreach (string line in _lines) {
        builder.Append(line).Append('\n');
      }
      return builder.ToString();
    }
  }
}

/// The trace of the work that runs: the TraceLog that Use made current for the calling
/// asynchronous flow, otherwise that of the process. A host that carries out the commands of
/// several users side by side in one process, as the daemon of lip does, gives each its own.
internal static class RunTrace {
  private static readonly AsyncLocal<TraceLog?> s_current = new();

  /// The trace of the process.
  public static TraceLog Process { get; } = new();

  /// The current trace.
  public static TraceLog Current => s_current.Value ?? Process;

  /// Makes trace the current one for the rest of the calling asynchronous flow.
  public static void Use(TraceLog trace) => s_current.Value = trace;

  public static void Write(string category, string message) => Current.Write(category, message);

  /// Every line written so far to the current trace, oldest first.
  public static string Dump() => Current.Dump();
}
