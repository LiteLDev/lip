using System.Diagnostics;

namespace Lip.Sdk.Tests.PackageFile;

/// Another process that takes a lock on a file as the SDK for Java does, with a record lock, and
/// holds it until it is disposed or killed. Only where OperatingSystem.IsLinux.
public sealed class LockProcess : IDisposable {
  private const string Script = """
      import fcntl, sys
      with open(sys.argv[1], "a") as file:
          try:
              fcntl.lockf(file, fcntl.LOCK_EX | fcntl.LOCK_NB)
          except OSError:
              print("busy", flush=True)
          else:
              print("held", flush=True)
              sys.stdin.read()
      """;

  private readonly Process _process;
  private bool _disposed;

  private LockProcess(Process process, bool held) {
    _process = process;
    Held = held;
  }

  /// Whether the process got the lock.
  public bool Held { get; }

  public static LockProcess Start(string path) {
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    Process process = Process.Start(new ProcessStartInfo("python3", ["-c", Script, path]) {
      RedirectStandardInput = true,
      RedirectStandardOutput = true,
    })!;
    string? answer = process.StandardOutput.ReadLine();
    return answer is "held" or "busy"
        ? new LockProcess(process, answer == "held")
        : throw new InvalidOperationException($"The lock process answered '{answer}'.");
  }

  public void Kill() {
    _process.Kill();
    _process.WaitForExit();
  }

  public void Dispose() {
    if (_disposed) {
      return;
    }

    _disposed = true;
    if (!_process.HasExited) {
      _process.StandardInput.Close();
      _process.WaitForExit();
    }

    _process.Dispose();
  }
}
