using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Lip.Cli.Infrastructure;

/// In-memory ring buffer of what a command did, written to failure reports by ErrorReporter.
public sealed class TraceLog {
  private const int Capacity = 2000;

  private readonly Stopwatch _clock = Stopwatch.StartNew();
  private readonly Lock _lock = new();
  private readonly string[] _entries = new string[Capacity];
  private int _next;
  private int _count;

  public void Write(string category, string message) {
    string entry = string.Create(
        CultureInfo.InvariantCulture,
        $"{_clock.Elapsed.TotalSeconds,8:F3}s [{category}] {message}");
    lock (_lock) {
      _entries[_next] = entry;
      _next = (_next + 1) % Capacity;
      if (_count < Capacity) {
        _count++;
      }
    }
  }

  public string Dump() {
    lock (_lock) {
      if (_count == 0) {
        return "(no trace entries)\n";
      }

      StringBuilder sb = new();
      int start = (_next - _count + Capacity) % Capacity;
      for (int i = 0; i < _count; i++) {
        sb.Append(_entries[(start + i) % Capacity]).Append('\n');
      }

      return sb.ToString();
    }
  }
}

public static class RunTrace {
  private static readonly AsyncLocal<TraceLog?> s_current = new();

  public static TraceLog Process { get; } = new();

  public static TraceLog Current => s_current.Value ?? Process;

  public static void Use(TraceLog trace) => s_current.Value = trace;

  public static void Write(string category, string message) => Current.Write(category, message);

  public static string Dump() => Current.Dump();
}
