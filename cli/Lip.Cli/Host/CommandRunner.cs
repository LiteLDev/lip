using CliWrap;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Host;

namespace Lip.Cli.Host;

/// Runs hook commands for the SDK (protocol/lip-workspace.7.scd, "Terms" and "Running programs").
public class CommandRunner(Func<Stream>? openOutput = null, string platform = GameSetup.ServerPlatform)
    : ICommandRunner {
  public string Platform { get; } = platform;

  private readonly Invocation _invocation = Invocation.Current;
  private readonly Func<Stream> _openOutput =
      openOutput ?? Invocation.Current.OpenStandardError;

  public async Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> env,
      IReporter output,
      CancellationToken cancellationToken) {
    string workingDirectory = directory;
    using Stream stdErrStream = _openOutput();
    PipeTarget target = PipeTarget.Merge(
        PipeTarget.ToStream(stdErrStream),
        PipeTarget.ToDelegate(line => RunTrace.Write("hook", $"| {line}")));

    ProgramStartInfo start;
    try {
      start = WorkspaceProgram.HookCommand(
          command, ProgramHost.For(_invocation, Platform, workingDirectory));
    }
    catch (InvalidOperationException ex) {
      RunTrace.Write("hook", $"'{command}' could not be started: {ex.Message}");
      throw WithData(
          new CommandFailedException(
              $"Could not run the command in '{workingDirectory}' for the platform {Platform}:"
              + $" {ex.Message}",
              ex),
          command,
          workingDirectory,
          exitCode: null);
    }

    string program = start.FileName;
    RunTrace.Write("hook", $"Running '{command}' for {Platform} with {program}"
        + $" {string.Join(' ', start.Arguments.Take(start.Arguments.Count - 1))}"
        + $" in {workingDirectory}"
        + string.Concat(start.EnvironmentOverrides.Select(v => $", {v.Key}={v.Value}")));
    CommandResult result;
    try {
      Command cli = CliWrap.Cli.Wrap(start.FileName);
      cli = start.VerbatimArguments
          ? cli.WithArguments(start.JoinedArguments)
          : cli.WithArguments(start.Arguments);
      Dictionary<string, string?> variables = new(
          OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
      foreach ((string name, string? value) in _invocation.EnvironmentChanges()) {
        variables[name] = value;
      }

      foreach ((string name, string value) in start.EnvironmentOverrides) {
        variables[name] = value;
      }

      foreach ((string name, string value) in env) {
        variables[name] = value;
      }

      result = await cli
          .WithWorkingDirectory(start.WorkingDirectory)
          .WithEnvironmentVariables(variables)
          .WithStandardInputPipe(PipeSource.Null)
          .WithStandardOutputPipe(target)
          .WithStandardErrorPipe(target)
          .WithValidation(CommandResultValidation.None)
          .ExecuteAsync(cancellationToken);
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      RunTrace.Write("hook", $"'{command}' could not be started: {ex.GetType().Name}: {ex.Message}");
      throw WithData(
          new CommandFailedException(
              $"Could not start {program} in '{workingDirectory}' to run the command.", ex),
          command,
          workingDirectory,
          exitCode: null);
    }

    RunTrace.Write("hook", $"'{command}' exited with code {result.ExitCode}"
        + $" after {result.RunTime.TotalMilliseconds:0} ms");
    return result.ExitCode;
  }

  private static CommandFailedException WithData(
      CommandFailedException ex, string command, string workingDirectory, int? exitCode) {
    ex.Data["Command"] = command;
    ex.Data["Working directory"] = workingDirectory;
    if (exitCode is int code) {
      ex.Data["Exit code"] = code;
    }

    return ex;
  }
}
