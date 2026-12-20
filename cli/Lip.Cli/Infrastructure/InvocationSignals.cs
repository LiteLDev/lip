using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Lip.Cli.Host;
using Lip.Sdk.Infrastructure;

namespace Lip.Cli.Infrastructure;

/// What the lip CLI adds to an invocation (Invocation): what the signals that it receives make
/// lip do, and whether its command replaced lip.
public static class InvocationSignals {
  private static readonly ConditionalWeakTable<Invocation, StrongBox<bool>> _replaced = [];

  extension(Invocation invocation) {
    /// Set when the command replaced the executable file of lip, or started an installer that
    /// does (protocol/lip-self-update.1.scd): the daemon then exits (protocol/lip-daemon.1.scd,
    /// "Exiting").
    public bool LipReplaced {
      get => _replaced.TryGetValue(invocation, out StrongBox<bool>? replaced) && replaced.Value;
      set => _replaced.GetOrCreateValue(invocation).Value = value;
    }

    /// lip receives the signal: SIGINT, SIGQUIT, SIGTERM or SIGHUP, or a console control signal
    /// as .NET maps it to one of these. Returns true when lip goes on, false when the signal ends
    /// lip at once (protocol/lip.1.scd, "Workspace operations"; protocol/lip-run.1.scd, "Stopping" and
    /// "Attaching").
    public bool Signal(PosixSignal signal) {
      if (signal is PosixSignal.SIGHUP or PosixSignal.SIGTERM
          && invocation.RequestDetach($"Detached by {signal}")) {
        return true;
      }

      // .NET maps Ctrl+Break to SIGQUIT on Windows, where it is a console control signal.
      if ((signal != PosixSignal.SIGQUIT || OperatingSystem.IsWindows())
          && invocation.RequestStop($"Asked to stop by {signal}")) {
        return true;
      }

      if (signal is PosixSignal.SIGINT or PosixSignal.SIGQUIT && invocation.AnyTransactionOpen) {
        return invocation.RequestCancellation(() => invocation.Error.WriteLine(
            "Cancelling... (press Ctrl+C again to exit at once)"));
      }

      return false;
    }
  }
}
