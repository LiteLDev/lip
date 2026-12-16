namespace Lip.Sdk.Host;

/// Runs the hook commands of a workspace for the SDK (prot/lip-sdk.3.scd, "Host interfaces",
/// CommandRunner; prot/lip-workspace.7.scd, "Running programs"). The host knows the platform of
/// the workspace and chooses the program that runs a command: lip runs it with sh, with cmd, or
/// with cmd through Wine, and prepares the system for it ("System dependencies").
public interface ICommandRunner {
  /// Runs command with the workspace root directory as its working directory, with the
  /// environment variables of the host and those of environment on top of them, and returns its
  /// exit code. output receives what it writes to its standard output and standard error; when
  /// null, the host decides where that goes. Throws
  /// Infrastructure.CommandFailedException when the command cannot be started, and
  /// OperationCanceledException when cancellationToken is cancelled; anything else that it throws,
  /// such as a failure to prepare the system, the operation throws as it is.
  Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> environment,
      Stream? output,
      CancellationToken cancellationToken);
}
