using System.IO.Abstractions;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.PublicApi;
using Lip.Sdk.Services;

namespace Lip.Cli.Host;

/// The clients of the SDK that lip carries out its commands with, with what lip does for them as
/// the host (HostServices): running hook commands with sh, cmd or Wine (CommandRunner),
/// preparing the system for them (WorkspaceSystemPreparer), and installing the server
/// (BdsGameProvider).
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

  /// What lip does for a client of the SDK as its host. The command runner and the game provider
  /// prepare the system (WorkspaceSystemPreparer).
  public static HostServices Services(
      IFileSystem fileSystem, IUserInteraction userInteraction, Func<Stream>? hookOutput = null) {
    WorkspaceSystemPreparer systemPreparer = new(fileSystem, userInteraction);
    return new(new CommandRunner(hookOutput, systemPreparer)) {
      GameProvider = new BdsGameProvider(
          fileSystem, userInteraction, new FileDownloader(userInteraction), systemPreparer),
      Reporter = new UserInteractionReporter(userInteraction),
      Confirmer = new UserInteractionConfirmer(userInteraction),
    };
  }

  /// Gives what lip does as the host of client the options of the command that it carries out:
  /// --accept-rosetta-license, for preparing the system; -y, --yes, for the hook commands; when
  /// it agrees to change the game (game), and --accept-eula (acceptEula), for a setup
  /// (UserInteractionConfirmer).
  public static void UseOptions(
      LipClient client,
      bool acceptRosettaLicense,
      bool assumeYes,
      GameConsent game = GameConsent.Never,
      bool acceptEula = false) {
    if (client.Host?.CommandRunner is CommandRunner runner) {
      runner.AcceptRosettaLicense = acceptRosettaLicense;
    }

    if (client.Host?.GameProvider is BdsGameProvider provider) {
      provider.AcceptRosettaLicense = acceptRosettaLicense;
    }

    if (client.Host?.Confirmer is UserInteractionConfirmer confirmer) {
      confirmer.AssumeYes = assumeYes;
      confirmer.Game = game;
      confirmer.AcceptEula = acceptEula;
    }
  }

  /// Prepares the system for the workspace of client through its command runner
  /// (CommandRunner.PrepareSystem; prot/lip-workspace.7.scd, "System dependencies"), with the
  /// options that UseOptions gave; nothing for a client whose host is not lip.
  public static async Task PrepareSystem(LipClient client, CancellationToken cancellationToken) {
    if (client.Host?.CommandRunner is CommandRunner runner) {
      await runner.PrepareSystem(client.WorkspaceRoot, cancellationToken);
    }
  }

  /// Makes the environment of this process the one that the SDK reads (HostEnvironment.Default),
  /// and configures the HTTP requests of lip (HostEnvironment.ConfigureHttp): before each, lip
  /// checks that .NET can load OpenSSL (OpenSsl.EnsureLoadable).
  public static void Initialize() {
    HostEnvironment.Default = Invocation.Process.Environment;
    HostEnvironment.ConfigureHttp(Invocation.Process.Environment, OpenSsl.EnsureLoadable);
  }
}
