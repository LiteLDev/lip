using System.IO.Abstractions;
using Lip.Sdk;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PublicApi;
using Lip.Sdk.Services;

namespace Lip.Cli.Host;

/// The clients of the SDK that lip carries out its commands with, with what lip does for them as
/// the host (HostServices): running hook commands with sh, cmd or Wine (CommandRunner), asking
/// the user and preparing the system for them (UserInteractionConfirmer,
/// WorkspaceSystemPreparer), and installing the server (BdsGameProvider).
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
        fileSystem, userInteraction, Services(fileSystem, userInteraction, hookOutput, workspace),
        workspace);
  }

  /// What lip does for a client of the SDK as its host, in the workspace whose root is workspace,
  /// or the current directory of the file system when it is not given. The confirmer prepares the
  /// system for hook commands, and the game provider for the Windows server
  /// (WorkspaceSystemPreparer).
  public static HostServices Services(
      IFileSystem fileSystem,
      IUserInteraction userInteraction,
      Func<Stream>? hookOutput = null,
      string? workspace = null) {
    WorkspaceSystemPreparer systemPreparer = new(fileSystem, userInteraction);
    return new(new CommandRunner(hookOutput)) {
      GameProvider = new BdsGameProvider(
          fileSystem, userInteraction, new FileDownloader(userInteraction), systemPreparer),
      Reporter = new UserInteractionReporter(userInteraction),
      Confirmer = new UserInteractionConfirmer(
          userInteraction, systemPreparer,
          () => workspace ?? fileSystem.Directory.GetCurrentDirectory()),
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
    if (client.Host?.GameProvider is BdsGameProvider provider) {
      provider.AcceptRosettaLicense = acceptRosettaLicense;
    }

    if (client.Host?.Confirmer is UserInteractionConfirmer confirmer) {
      confirmer.AcceptRosettaLicense = acceptRosettaLicense;
      confirmer.AssumeYes = assumeYes;
      confirmer.Game = game;
      confirmer.AcceptEula = acceptEula;
    }
  }

  /// Before lip carries out a command that may set up the game, it names the packages that the
  /// setup leaves out and asks the user on the terminal whether to uninstall them
  /// (prot/lip-setup.1.scd, "Setting up"); the SDK asks nothing about them (prot/lip-sdk.3.scd,
  /// "Packages that an operation uninstalls"). dryRun carries out the command as a dry run with
  /// the client it is given, which shows nothing; when that fails, the command itself fails and
  /// tells why. Fails, changing nothing, when the user does not answer yes, or cannot be asked.
  public static async Task ConfirmLeftOut(
      LipClient client, Func<LipClient, Task<OperationResult>> dryRun) {
    OperationResult planned;
    try {
      planned = await dryRun(client.WithUserInteraction(new SilentUserInteraction()));
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      return;
    }

    if (planned.LeftOut is not { } leftOut) {
      return;
    }

    IUserInteraction ui = client.UserInteraction;
    string packages = string.Join(", ", leftOut.Packages);
    await ui.PrintWarning($"These packages have no version for {leftOut.Setup}, so the setup"
        + $" uninstalls them: {packages}");
    string answer;
    try {
      answer = await ui.Ask("yes to uninstall them, or anything else to stop");
    }
    catch (CannotAskException ex) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          $"lip setup would uninstall {packages}, which have no version for {leftOut.Setup}, but"
          + " cannot ask you to confirm it here. Uninstall them first with 'lip uninstall "
          + string.Join(' ', leftOut.Names) + "', then set up again.",
          ex);
    }

    if (!GameSetup.IsYes(answer)) {
      throw new LipException(
          ErrorCodes.PkgOperationFailed,
          "You did not confirm uninstalling the packages, so lip did not change the workspace.");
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
