using System.Globalization;
using System.IO.Abstractions;
using Lip.Sdk.Config;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;
using Lip.Sdk.PublicApi;
using Lip.Sdk.Services;

namespace Lip.Cli.Host;

/// lip run (prot/lip-run.1.scd): runs the server of a workspace, a program of the system that lip
/// runs on, which the SDK does not run.
public static class ServerRun {
  /// Runs the server of the workspace of client for the current invocation (Invocation) and
  /// returns its exit code. The server reads what lip reads from input; it is asked to stop when
  /// the invocation receives SIGINT, SIGTERM or SIGHUP, or on Windows a console control signal,
  /// none of which then ends lip, or when it is abandoned. inputIsConsole: input is an
  /// interactive Windows console. acceptRosettaLicense: --accept-rosetta-license.
  public static Task<int> Run(
      LipClient client, Stream input, bool inputIsConsole, bool acceptRosettaLicense = false) =>
      Run(
          client,
          input,
          inputIsConsole,
          Invocation.Current.ListenForStop,
          PipedProgramStarter.ForCurrent(),
          new ServerRunOptions { AcceptRosettaLicense = acceptRosettaLicense });

  /// Runs the server as Run does, started by starter and asked to stop through listen: for the
  /// interface (prot/lip-tui.1.scd, "Server"), which reads the output of the server itself.
  public static Task<int> Run(
      LipClient client,
      Stream input,
      StopListener listen,
      IProgramStarter starter,
      ServerRunOptions? options = null) =>
      Run(client, input, inputIsConsole: false, listen, starter, options);

  /// lip run (prot/lip-run.1.scd): takes the server lock and holds it until it returns; takes the
  /// workspace lock, recovers an interrupted operation, releases the lock, then runs the server
  /// that the game and the loader choose, for the environment of prot/lip.1.scd, "Environment";
  /// restarts it as "Restarting" says, reading restart of the workspace configuration when it
  /// exits; and returns the exit code of the server that ran last. The server reads the bytes
  /// read from input, and the line "stop" when lip is first asked to stop (listen);
  /// inputIsConsole when input is an interactive Windows console. Throws when a step before a
  /// server starts fails.
  public static async Task<int> Run(
      LipClient client,
      Stream input,
      bool inputIsConsole,
      StopListener listen,
      IProgramStarter starter,
      ServerRunOptions? options = null) {
    options ??= new ServerRunOptions();
    WorkspaceForRun run = await client.OpenForRun();
    IFileSystem fs = client.FileSystem;
    IUserInteraction ui = client.UserInteraction;
    string root = client.WorkspaceRoot;
    LockStore lockStore = new(fs);
    lockStore.CreateLipDirectory(root);
    using ServerLock serverLock = ServerLock.Acquire(fs, lockStore.GetServerLockPath(root), root);
    RestartPolicy policy = options.Restart;
    using ServerSession session = new(
        starter, input, inputIsConsole, listen, ui.PrintWarning, policy.Time);
    // When the server was restarted within the window.
    List<DateTimeOffset> restarts = [];
    while (true) {
      int exitCode = await RunServer(client, run, session, options);
      if (exitCode == 0 || session.StopRequested) {
        return exitCode;
      }

      string restart;
      try {
        restart = await new ConfigStore(fs, ui, () => root)
            .GetAsync(Scope.Workspace, ConfigStore.RestartKey) ?? ConfigStore.RestartNever;
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        // lip run exits with the exit code of the server all the same.
        RunTrace.Write("run", $"Cannot read the workspace configuration: {ex.Message}");
        restart = ConfigStore.RestartNever;
      }

      RunTrace.Write("run", $"restart is {restart}");
      if (restart != ConfigStore.RestartOnFailure) {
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

  /// Steps 2 to 7 of lip run (prot/lip-run.1.scd): runs the server once in session.
  private static async Task<int> RunServer(
      LipClient client, WorkspaceForRun run, ServerSession session, ServerRunOptions options) {
    RunWorkspace workspace = await run.Read();
    string root = workspace.Root;
    LockFile? lockFile = workspace.Lock;
    Sdk.Mcmod.LipEnvironment environment = workspace.Environment;
    // The server is chosen by the game and the loader (prot/lip-run.1.scd).
    if (GameSetup.Game(lockFile) is not { } game) {
      throw new InvalidOperationException(
          "There is no server to run: this workspace has no game. Set it up first, e.g. with"
          + " 'lip setup' for the newest game, or 'lip setup --loader levilamina' for the newest"
          + " game with LeviLamina (see 'lip setup --help').");
    }

    GameBuild build = GameSetup.BuildOf(game);
    LockedPackage? loaderPackage = GameSetup.Loader(lockFile);
    bool loader = loaderPackage is not null;
    string fileName = WorkspaceProgram.ServerFile(loader, build);
    string server = client.FileSystem.Path.Join(root, fileName);
    bool linuxServer = fileName == WorkspaceProgram.LinuxServerFileName;
    if (linuxServer && !WorkspaceProgram.RunsLinuxServer) {
      throw new InvalidOperationException(
          $"The game of this workspace is the Linux server {PackageDisplay.Name(game)}"
          + $" {game.Version}, which lip runs only on Linux on x64. Run it there, or set up the"
          + " Windows server with 'lip setup --game <version> --build windows'.");
    }

    if (!client.FileSystem.File.Exists(server)) {
      // A setup with the versions that the workspace has installs nothing (prot/
      // lip-setup.md, "Setting up"), and uninstalling the game keeps it while the loader needs
      // it, so lip cannot bring the file back here: the message says what does.
      string setup = $"lip setup --game {game.Version}"
          + (build == GameBuild.Linux ? " --build linux" : "")
          + (loaderPackage is null ? "" : $" --loader levilamina@{loaderPackage.Version}");
      throw new FileNotFoundException(
          $"There is no server to run: '{server}' is not a file, though the workspace has the"
          + $" game {PackageDisplay.Name(game)} {game.Version}"
          + (loader ? " with a loader" : "") + ". It may have been deleted or moved by hand."
          + " lip does not install a package again that is installed in the same version, so"
          + " setting up the same versions here does not bring the file back. Restore it from"
          + $" a backup, or run '{setup}' in an empty folder and copy the file from there.",
          server);
    }

    // lip prepares the system with the system preparer of its host (LipClients).
    if (!linuxServer
        && client.Host?.Confirmer is UserInteractionConfirmer { SystemPreparer: { } preparer }) {
      await preparer.Prepare(
          environment.Platform, root, options.AcceptRosettaLicense, CancellationToken.None);
    }

    ProgramHost host = ProgramHost.Current(environment.Platform, root);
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
          + $" platform {environment.Platform}: {ex.Message}",
          ex);
    }
  }
}
