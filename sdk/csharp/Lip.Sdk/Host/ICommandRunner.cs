namespace Lip.Sdk.Host;

/// Runs hook commands in a workspace for the SDK (protocol/lip-sdk.3.scd, "Host interfaces";
/// protocol/lip-workspace.7.scd, "Running programs").
public interface ICommandRunner {
  /// Runs command in directory with env overlaid on the host environment, sending output to
  /// output, and returns its exit code.
  Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> env,
      IReporter output,
      CancellationToken cancellationToken);
}
