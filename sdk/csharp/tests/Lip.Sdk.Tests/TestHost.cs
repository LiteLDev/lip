using System.Runtime.CompilerServices;
using CliWrap;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;

namespace Lip.Sdk.Tests;

/// The host of the SDK in the tests (Host.IEnvironment): the directories of lip as the platform
/// conventions place them for the user that runs the tests (prot/lip-userspace.7.scd,
/// "Directories"), and the environment variables of the process. It has no time zone or locale:
/// the tests decide the region (TestRegion).
internal sealed class TestEnvironment : IEnvironment {
  public static TestEnvironment Instance { get; } = new();

  public string AppName => "lip";

  public string UserAgent => "lip";

  public string Platform => "win-x64";

  public string ConfigDirectory => OperatingSystem.IsWindows()
      ? Path.Join(Folder(Environment.SpecialFolder.ApplicationData), "lip")
      : Path.Join(XdgHome("XDG_CONFIG_HOME", ".config"), "lip");

  public string CacheDirectory => OperatingSystem.IsWindows()
      ? Path.Join(Folder(Environment.SpecialFolder.LocalApplicationData), "lip", "Cache")
      : Path.Join(XdgHome("XDG_CACHE_HOME", ".cache"), "lip");

  public string DataDirectory => OperatingSystem.IsWindows()
      ? Path.Join(Folder(Environment.SpecialFolder.LocalApplicationData), "lip", "Data")
      : Path.Join(XdgHome("XDG_DATA_HOME", Path.Join(".local", "share")), "lip");

  public string StateDirectory => OperatingSystem.IsWindows()
      ? Path.Join(Folder(Environment.SpecialFolder.LocalApplicationData), "lip", "State")
      : Path.Join(XdgHome("XDG_STATE_HOME", Path.Join(".local", "state")), "lip");

  public string? TimeZone => null;

  public IReadOnlyList<string?> Locales => [];

  public HttpMessageHandler? HttpHandler => null;

  public Uri? ProxyFor(Uri destination) => null;

  public string? GetEnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);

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
  public static string Config => HostEnvironment.Current.ConfigDirectory;

  public static string Cache => HostEnvironment.Current.CacheDirectory;

  public static string Data => HostEnvironment.Current.DataDirectory;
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
      IReadOnlyDictionary<string, string> environment,
      Stream? output,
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
/// Windows, sh -c elsewhere (prot/lip-workspace.7.scd, "Running programs"), without Wine.
internal sealed class ShellCommandRunner : ICommandRunner {
  public async Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> environment,
      Stream? output,
      CancellationToken cancellationToken) {
    Command cli = OperatingSystem.IsWindows()
        ? Cli.Wrap(Path.Join(Environment.SystemDirectory, "cmd.exe"))
            .WithArguments($"/s /c \"{command}\"")
        : Cli.Wrap("sh").WithArguments(["-c", command]);
    CommandResult result = await cli
        .WithWorkingDirectory(directory)
        .WithEnvironmentVariables(environment.ToDictionary(v => v.Key, v => (string?)v.Value))
        .WithStandardOutputPipe(output is null ? PipeTarget.Null : PipeTarget.ToStream(output))
        .WithStandardErrorPipe(output is null ? PipeTarget.Null : PipeTarget.ToStream(output))
        .WithValidation(CommandResultValidation.None)
        .ExecuteAsync(cancellationToken);
    return result.ExitCode;
  }
}
