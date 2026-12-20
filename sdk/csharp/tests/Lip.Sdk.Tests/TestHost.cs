using System.Diagnostics;
using System.Runtime.CompilerServices;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;

namespace Lip.Sdk.Tests;

/// The host of the SDK in the tests (Host.IEnvironment): the directories of lip as the platform
/// conventions place them for the user that runs the tests (protocol/lip-userspace.7.scd,
/// "Directories"), and the environment variables of the process. It has no time zone or locale:
/// the tests decide the region (TestRegion).
internal sealed class TestEnvironment : IEnvironment {
  private static readonly HttpMessageHandler s_transport = new SocketsHttpHandler {
    UseProxy = true,
  };

  public static TestEnvironment Instance { get; } = new();

  public string AppName => "lip";

  public string UserAgent => "lip";

  public string Platform => "win-x64";

  public string ConfigDir => OperatingSystem.IsWindows()
      ? Path.Join(Folder(Environment.SpecialFolder.ApplicationData), "lip")
      : Path.Join(XdgHome("XDG_CONFIG_HOME", ".config"), "lip");

  public string CacheDir => OperatingSystem.IsWindows()
      ? Path.Join(Folder(Environment.SpecialFolder.LocalApplicationData), "lip", "Cache")
      : Path.Join(XdgHome("XDG_CACHE_HOME", ".cache"), "lip");

  public string DataDir => OperatingSystem.IsWindows()
      ? Path.Join(Folder(Environment.SpecialFolder.LocalApplicationData), "lip", "Data")
      : Path.Join(XdgHome("XDG_DATA_HOME", Path.Join(".local", "share")), "lip");

  public string StateDir => OperatingSystem.IsWindows()
      ? Path.Join(Folder(Environment.SpecialFolder.LocalApplicationData), "lip", "State")
      : Path.Join(XdgHome("XDG_STATE_HOME", Path.Join(".local", "state")), "lip");

  public string TimeZone => "";

  public IReadOnlyList<string> Locales => [];

  public HttpMessageHandler Transport => s_transport;

  public Uri? ProxyFor(Uri url) => null;

  public string? GetEnv(string name) => Environment.GetEnvironmentVariable(name);

  [ModuleInitializer]
  internal static void UseInTests() => HostEnvironment.Default ??= Instance;

  private static string Folder(Environment.SpecialFolder folder) =>
      Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);

  private static string XdgHome(string variable, string defaultBelowHome) =>
      Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value
          && Path.IsPathRooted(value)
          ? value
          : Path.Join(Folder(Environment.SpecialFolder.UserProfile), defaultBelowHome);
}

/// The directories of lip in the tests (TestEnvironment).
internal static class LipDirectories {
  public static string Config => HostEnvironment.Current.ConfigDir;

  public static string Cache => HostEnvironment.Current.CacheDir;

  public static string Data => HostEnvironment.Current.DataDir;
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
