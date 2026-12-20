using System.Globalization;
using System.IO.Abstractions;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Config;
using Lip.Sdk.Engine;
using Lip.Sdk.PackageFile;

namespace Lip.Cli.Host;

/// lip run (protocol/lip-run.1.scd): runs the server of a workspace, a program of the system that lip
/// runs on, which the SDK does not run.
public static class ServerRun {
  public static Task<int> Run(
      LipWorkspace workspace, Stream input, bool inputIsConsole, bool acceptRosettaLicense = false) =>
      Run(
          workspace,
          input,
          inputIsConsole,
          Invocation.Current.ListenForStop,
          PipedProgramStarter.ForCurrent(),
          new ServerRunOptions { AcceptRosettaLicense = acceptRosettaLicense });

  public static Task<int> Run(
      LipWorkspace workspace,
      Stream input,
      StopListener listen,
      IProgramStarter starter,
      ServerRunOptions? options = null) =>
      Run(workspace, input, inputIsConsole: false, listen, starter, options);

  public static async Task<int> Run(
      LipWorkspace workspace,
      Stream input,
      bool inputIsConsole,
      StopListener listen,
      IProgramStarter starter,
      ServerRunOptions? options = null) {
    options ??= new ServerRunOptions();
    IFileSystem fs = workspace.FileSystem;
    IUserInteraction ui = workspace.UserInteraction;
    string root = workspace.WorkspaceRoot;
    ServerLock.EnsureLipDirectory(fs, root);
    using ServerLock serverLock = ServerLock.Acquire(fs, ServerLock.GetPath(fs, root), root);
    RestartPolicy policy = options.Restart;
    using ServerSession session = new(
        starter, input, inputIsConsole, listen, ui.PrintWarning, policy.Time);
    List<DateTimeOffset> restarts = [];
    while (true) {
      int exitCode = await RunServer(workspace, session, options);
      if (exitCode == 0 || session.StopRequested) {
        return exitCode;
      }

      string restart;
      try {
        restart = await workspace.ConfigStore.GetAsync(Scope.Workspace, Config.Restart) ?? "never";
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Lip.Sdk.LipException) {
        RunTrace.Write("run", $"Cannot read the workspace configuration: {ex.Message}");
        restart = "never";
      }

      RunTrace.Write("run", $"restart is {restart}");
      if (restart != "on-failure") {
        return exitCode;
      }

      DateTimeOffset now = policy.Time.GetUtcNow();
      restarts.RemoveAll(at => now - at >= policy.Window);
      string code = exitCode.ToString(CultureInfo.InvariantCulture);
      string limit = policy.Limit.ToString(CultureInfo.InvariantCulture) + " times within "
          + policy.Window.TotalMinutes.ToString("0.##", CultureInfo.InvariantCulture)
          + " minutes";
      if (restarts.Count >= policy.Limit) {
        await ui.PrintWarning(
            $"The server exited with code {code}. lip restarted it {limit}, so it does not"
            + " restart it again. Look at what the server wrote above for why it fails.");
        return exitCode;
      }

      restarts.Add(now);
      await ui.PrintWarning(
          $"The server exited with code {code}, and restart is on-failure: lip restarts it in"
          + $" {policy.Delay.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture)}"
          + $" seconds (restart {restarts.Count.ToString(CultureInfo.InvariantCulture)}, at most"
          + $" {limit}).");
      options.Restarting?.Invoke(exitCode);
      await Task.WhenAny(Task.Delay(policy.Delay, policy.Time), session.Stopped);
      if (session.StopRequested) {
        RunTrace.Write("run", "Asked to stop while waiting to restart the server");
        return exitCode;
      }
    }
  }

  private static async Task<int> RunServer(
      LipWorkspace workspace, ServerSession session, ServerRunOptions options) {
    string root = workspace.WorkspaceRoot;
    Engine engine = await workspace.OpenEngineAsync();
    await engine.RecoverAsync();
    StateFile? state = PackageFile.ReadState(root);
    if (state is { Side: not "server" }) {
      throw new Lip.Sdk.LipException(
          Lip.Sdk.ErrorCodes.PkgInvalidState,
          $"This workspace is for '{state.Side}', not 'server'.");
    }

    string platform = state?.Platform ?? GameSetup.ServerPlatform;

    if (state?.Game is not { } game) {
      throw new InvalidOperationException(
          "There is no server to run: this workspace has no game. Set it up first, e.g. with"
          + " 'lip setup' for the newest game, or 'lip setup --loader levilamina' for the newest"
          + " game with LeviLamina (see 'lip setup --help').");
    }

    GameBuild build = GameSetup.BuildOf(game);
    StatePackage? loaderPackage = GameSetup.Loader(state);
    bool loader = loaderPackage is not null;
    string fileName = WorkspaceProgram.ServerFile(loader, build);
    string server = workspace.FileSystem.Path.Join(root, fileName);
    bool linuxServer = fileName == WorkspaceProgram.LinuxServerFileName;
    if (linuxServer && !WorkspaceProgram.RunsLinuxServer) {
      throw new InvalidOperationException(
          $"The game of this workspace is the Linux server {game.Build}, which lip runs only on"
          + " Linux on x64. Run it there, or set up the Windows server with"
          + " 'lip setup --game <version> --build windows'.");
    }

    if (!workspace.FileSystem.File.Exists(server)) {
      string setup = $"lip setup --game {game.Build}"
          + (build == GameBuild.Linux ? " --build linux" : "")
          + (loaderPackage is null ? "" : $" --loader levilamina@{loaderPackage.Manifest.Version}");
      throw new FileNotFoundException(
          $"There is no server to run: '{server}' is not a file, though the workspace has the"
          + $" game {game.Build}"
          + (loader ? " with a loader" : "") + ". It may have been deleted or moved by hand."
          + " Restore it from a backup (setting up the same versions here does not bring the file"
          + $" back), or run '{setup}' in an empty folder and copy the file from there.",
          server);
    }

    if (!linuxServer
        && workspace.Host.Confirmer is UserInteractionConfirmer { SystemPreparer: { } preparer }) {
      await preparer.Prepare(
          platform, root, options.AcceptRosettaLicense, CancellationToken.None);
    }

    ProgramHost host = ProgramHost.Current(platform, root);
    bool throughWine = !linuxServer && WorkspaceProgram.RunsThroughWine(host);
    string program = throughWine ? host.Wine ?? "Wine" : server;
    try {
      ProgramStartInfo start = linuxServer
          ? WorkspaceProgram.LinuxServer(host)
          : WorkspaceProgram.Server(host, fileName);
      return await session.RunServer(start, options.Started);
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception
        or InvalidOperationException) {
      throw new InvalidOperationException(
          $"Could not start the server: lip could not run {program} in '{root}' for the"
          + $" platform {platform}: {ex.Message}",
          ex);
    }
  }
}
