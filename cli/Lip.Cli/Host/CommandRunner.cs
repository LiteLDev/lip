using CliWrap;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;

namespace Lip.Cli.Host;

/// Runs hook commands for the SDK (prot/lip-workspace.7.scd, "Terms" and "Running programs"):
/// sh -c for a platform that is not a Windows platform, cmd /s /c for a Windows platform, through
/// the Wine of lip off Windows. Their standard output and standard error go to the stream that
/// the SDK gives, otherwise to the one that openOutput opens for each command: the standard error
/// of lip when it is not given. They run with the environment variables of the invocation the
/// runner is created for (Invocation).
public class CommandRunner(Func<Stream>? openOutput = null) : ICommandRunner {
  private readonly Invocation _invocation = Invocation.Current;
  private readonly Func<Stream> _openOutput =
      openOutput ?? Invocation.Current.OpenStandardError;

  public async Task<int> RunAsync(
      string directory,
      string command,
      string platform,
      IReadOnlyDictionary<string, string> environment,
      Stream? output,
      CancellationToken cancellationToken) {
    string workingDirectory = directory;
    using Stream? opened = output is null ? _openOutput() : null;
    Stream stdErrStream = output ?? opened!;
    PipeTarget target = PipeTarget.Merge(
        PipeTarget.ToStream(stdErrStream),
        PipeTarget.ToDelegate(line => RunTrace.Write("hook", $"| {line}")));

    ProgramStartInfo start;
    try {
      start = WorkspaceProgram.HookCommand(
          command, ProgramHost.For(_invocation, platform, workingDirectory));
    }
    catch (InvalidOperationException ex) {
      RunTrace.Write("hook", $"'{command}' could not be started: {ex.Message}");
      throw WithData(
          new CommandFailedException(
              $"Could not run the command in '{workingDirectory}' for the platform {platform}:"
              + $" {ex.Message}",
              ex),
          command,
          workingDirectory,
          exitCode: null);
    }

    string program = start.FileName;
    RunTrace.Write("hook", $"Running '{command}' for {platform} with {program}"
        + $" {string.Join(' ', start.Arguments.Take(start.Arguments.Count - 1))}"
        + $" in {workingDirectory}"
        + string.Concat(start.EnvironmentOverrides.Select(v => $", {v.Key}={v.Value}")));
    CommandResult result;
    try {
      Command cli = CliWrap.Cli.Wrap(start.FileName);
      cli = start.VerbatimArguments
          ? cli.WithArguments(start.JoinedArguments)
          : cli.WithArguments(start.Arguments);
      // Windows compares the names of environment variables ignoring case, so that an override of
      // PATH replaces the Path of lip rather than standing beside it.
      Dictionary<string, string?> variables = new(
          OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
      foreach ((string name, string? value) in _invocation.EnvironmentChanges()) {
        variables[name] = value;
      }

      foreach ((string name, string value) in start.EnvironmentOverrides) {
        variables[name] = value;
      }

      // Those that the SDK gives come on top of those of lip.
      foreach ((string name, string value) in environment) {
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

  // The details, for the full report.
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
