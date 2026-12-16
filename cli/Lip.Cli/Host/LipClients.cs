using System.IO.Abstractions;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.PublicApi;
using Lip.Sdk.Services;

namespace Lip.Cli.Host;

/// The clients of the SDK that lip carries out its commands with, with what lip does for them as
/// the host (HostServices): running hook commands with sh, cmd or Wine (CommandRunner),
/// preparing the system (SystemDependencies), and installing the server (BdsGameProvider).
public static class LipClients {
  /// A client for the current invocation (Invocation), with the file system of this process.
  public static LipClient Create(IUserInteraction userInteraction) =>
      Create(new FileSystem(), userInteraction);

  /// A client for the current invocation. Hook commands write their output to the stream that
  /// hookOutput opens for each, instead of the standard error of lip. The workspace is workspace,
  /// an absolute path, when it is given: the workspace that the interface selected
  /// (prot/lip-tui.1.scd, "Workspaces"); otherwise the working directory of the invocation: of
  /// the file system for this process, otherwise that of the client that the invocation is of.
  public static LipClient Create(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      Func<Stream>? hookOutput = null,
      string? workspace = null) {
    Invocation invocation = Invocation.Current;
    workspace ??= invocation == Invocation.Process ? null : invocation.WorkingDirectory;
    return LipClient.Create(
        fileSystem, userInteraction, Services(fileSystem, userInteraction, hookOutput), workspace);
  }

  /// What lip does for a client of the SDK as its host.
  public static HostServices Services(
      IFileSystem fileSystem, IUserInteraction userInteraction, Func<Stream>? hookOutput = null) =>
      new(new CommandRunner(hookOutput)) {
        SystemPreparer = downloader =>
            SystemDependencies.Create(fileSystem, downloader, userInteraction),
        GameProvider = new BdsGameProvider(
            fileSystem, userInteraction, new FileDownloader(userInteraction),
            new ConfiguredSystemPreparer(fileSystem, userInteraction)),
        Reporter = new UserInteractionReporter(userInteraction),
        Confirmer = new UserInteractionConfirmer(userInteraction),
      };

  /// Makes the environment of this process the one that the SDK reads (HostEnvironment.Default),
  /// and configures the HTTP requests of lip (HostEnvironment.ConfigureHttp): before each, lip
  /// checks that .NET can load OpenSSL (OpenSsl.EnsureLoadable).
  public static void Initialize() {
    HostEnvironment.Default = Invocation.Process.Environment;
    HostEnvironment.ConfigureHttp(Invocation.Process.Environment, OpenSsl.EnsureLoadable);
  }

  /// Prepares the system as the commands do, downloading what it installs through the GitHub
  /// proxy that the configuration of the workspace gives (prot/config.toml.5.scd).
  private sealed class ConfiguredSystemPreparer(
      IFileSystem fileSystem, IUserInteraction userInteraction) : ISystemPreparer {
    public async Task Prepare(
        string platform,
        string workspaceRoot,
        bool acceptRosettaLicense,
        CancellationToken cancellationToken) {
      string? proxy = await new ConfigService(fileSystem, userInteraction, () => workspaceRoot)
          .GetEffectiveGithubProxy(dryRun: true);
      FileDownloader downloader = new(
          userInteraction, string.IsNullOrEmpty(proxy) ? null : Flurl.Url.Parse(proxy));
      await SystemDependencies.Create(fileSystem, downloader, userInteraction)
          .Prepare(platform, workspaceRoot, acceptRosettaLicense, cancellationToken);
    }
  }
}
