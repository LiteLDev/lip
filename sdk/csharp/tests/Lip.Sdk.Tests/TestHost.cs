using System.Diagnostics;
using System.Runtime.CompilerServices;
using Lip.Sdk.Internal.Infrastructure;

namespace Lip.Sdk.Tests;

/// The environment of the SDK in the tests: the cache of lip as the platform conventions place it
/// for the user that runs the tests (protocol/lip-userspace.7.scd, "Directories").
internal static class TestEnvironment {
  public static HostEnvironment Instance { get; } = new(
      "lip", "lip", LipDirectories.Cache, new SocketsHttpHandler { UseProxy = true });

  [ModuleInitializer]
  internal static void UseInTests() => HostContext.Default ??= Instance;
}

/// The directories of lip in the tests.
internal static class LipDirectories {
  public static string Cache { get; } = OperatingSystem.IsWindows()
      ? Path.Join(Folder(Environment.SpecialFolder.LocalApplicationData), "lip", "Cache")
      : Path.Join(XdgHome("XDG_CACHE_HOME", ".cache"), "lip");

  private static string Folder(Environment.SpecialFolder folder) =>
      Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);

  private static string XdgHome(string variable, string defaultBelowHome) =>
      Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value
          && Path.IsPathRooted(value)
          ? value
          : Path.Join(Folder(Environment.SpecialFolder.UserProfile), defaultBelowHome);
}

/// What a test sees of the hook commands that the SDK runs: each command and the workspace root
/// it runs in. A mock of it stands in for the host (HookRunner).
public interface IHookRunner {
  Task Run(string command, string workingDirectory);
}

/// The command runner of the host for a test (ICommandRunner): every command exits with code 0
/// unless the IHookRunner throws, which is a command that fails
/// (Infrastructure.CommandFailedException).
internal sealed class HookRunner(IHookRunner hooks) : ICommandRunner {
  public async Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> env,
      IReporter output,
      CancellationToken cancellationToken) {
    try {
      await hooks.Run(command, directory);
    }
    catch (Exception ex) when (ex is not (OperationCanceledException or CommandFailedException)) {
      throw new CommandFailedException(ex.Message, ex);
    }

    return 0;
  }
}

/// Runs hook commands for real, as lip does on the system that runs the tests: cmd /s /c on
/// Windows, sh -c elsewhere (protocol/lip-workspace.7.scd, "Running programs"), without Wine.
internal sealed class ShellCommandRunner : ICommandRunner {
  public async Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> env,
      IReporter output,
      CancellationToken cancellationToken) {
    ProcessStartInfo psi = OperatingSystem.IsWindows()
        ? new ProcessStartInfo(Path.Join(Environment.SystemDirectory, "cmd.exe")) {
          Arguments = $"/s /c \"{command}\"",
        }
        : new ProcessStartInfo("sh") {
          ArgumentList = { "-c", command },
        };
    psi.WorkingDirectory = directory;
    psi.UseShellExecute = false;
    psi.RedirectStandardOutput = true;
    psi.RedirectStandardError = true;
    foreach ((string k, string v) in env) {
      psi.Environment[k] = v;
    }

    using Process process = Process.Start(psi)
        ?? throw new CommandFailedException($"Could not start shell to run '{command}'.");
    Task<string> stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
    Task<string> stderr = process.StandardError.ReadToEndAsync(cancellationToken);
    await process.WaitForExitAsync(cancellationToken);
    string outText = await stdout;
    string errText = await stderr;
    if (outText.Length > 0) {
      output.Info(outText);
    }

    if (errText.Length > 0) {
      output.Warning(errText);
    }

    return process.ExitCode;
  }
}
