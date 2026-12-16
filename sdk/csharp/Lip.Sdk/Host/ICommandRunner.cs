namespace Lip.Sdk.Host;

/// Runs the hook commands of a workspace for the SDK (prot/lip-sdk.3.scd, "Host interfaces",
/// CommandRunner; prot/lip-workspace.7.scd, "Running programs"). The host chooses the program
/// that runs a command: lip runs it with sh, with cmd, or with cmd through Wine.
public interface ICommandRunner {
  /// Runs command with the workspace root directory as its working directory, for the platform
  /// of the environment of the workspace, with the environment variables of the host and those
  /// of environment on top of them, and returns its exit code. output receives what it writes to
  /// its standard output and standard error; when null, the host decides where that goes. Throws
  /// Infrastructure.CommandFailedException when the command cannot be started, and
  /// OperationCanceledException when cancellationToken is cancelled.
  Task<int> RunAsync(
      string directory,
      string command,
      string platform,
      IReadOnlyDictionary<string, string> environment,
      Stream? output,
      CancellationToken cancellationToken);
}
