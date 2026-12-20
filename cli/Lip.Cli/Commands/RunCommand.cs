using System.ComponentModel;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Servers;
using Lip.Cli.Workspaces;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

/// lip run (protocol/lip-run.1.scd).
public class RunCommand(LipWorkspace workspace) : AsyncCommand<RunCommand.Settings> {
  private readonly LipWorkspace _workspace = workspace;

  public class Settings : CommandSettings {
    [CommandOption("--managed")]
    [Description("Run the server in the daemon of lip, where it keeps running when this client"
        + " goes away, or attach to the one that runs")]
    public bool Managed { get; init; }

    [CommandOption("--detach")]
    [Description("With --managed: start the server, or find it running, without attaching")]
    public bool Detach { get; init; }

    [CommandOption("--accept-rosetta-license")]
    [Description("Accept the license of Rosetta 2 without being asked, when lip installs it"
        + " on a Mac with Apple silicon to run the server")]
    public bool AcceptRosettaLicense { get; init; }

    public override ValidationResult Validate() =>
        Detach && !Managed
            ? ValidationResult.Error("--detach is an option of 'lip run --managed' only.")
            : ValidationResult.Success();
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    Invocation invocation = Invocation.Current;
    if (settings.Managed) {
      return await RunManaged(
          invocation, settings.Detach, ServerSessions.Shared,
          acceptRosettaLicense: settings.AcceptRosettaLicense);
    }

    using Stream input = invocation.OpenStandardInput();
    return await ServerRun.Run(
        _workspace, input, invocation.InputIsConsole, settings.AcceptRosettaLicense);
  }

  public static async Task<int> RunManaged(
      Invocation invocation,
      bool detach,
      ServerSessions servers,
      Func<IUserInteraction, string, LipWorkspace>? createClient = null,
      bool acceptRosettaLicense = false) {
    if (invocation == Invocation.Process) {
      throw new InvalidOperationException(
          "lip run --managed needs the daemon of lip, which runs the managed server, but lip"
          + " carries out this command itself. Check what lip said above about the daemon, or"
          + " run the server without --managed.");
    }

    System.IO.Abstractions.FileSystem fileSystem = new();
    string workspace =
        new WorkspaceList(fileSystem, null).Normalize(invocation.WorkingDirectory);
    WorkspaceServer server = servers.For(workspace);
    Stream output = invocation.OpenStandardOutput();
    Stream error = invocation.OpenStandardError();
    ServerAttachment? attachment = detach
        ? null
        : new((bytes, toError) => {
          Stream stream = toError ? error : output;
          stream.Write(bytes);
          stream.Flush();
        });
    Task? starting = server.Start(
        interaction => createClient is not null
            ? createClient(interaction, workspace)
            : LipClients.Create(fileSystem, interaction, null, workspace),
        invocation,
        attachment,
        acceptRosettaLicense: acceptRosettaLicense);
    if (starting is not null) {
      await starting;
    } else if (attachment is not null && !server.Attach(attachment, replay: true)) {
      return server.ExitCode ?? 0;
    }

    if (attachment is null) {
      return 0;
    }

    TaskCompletionSource detached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    using CancellationTokenSource ended = new();
    using IDisposable detachRegistration =
        invocation.ListenForDetach(() => detached.TrySetResult());
    using IDisposable stopRegistration = invocation.ListenForStop(server.Stop);
    _ = Task.Run(() => Forward(invocation, server, ended.Token));
    try {
      if (await Task.WhenAny(attachment.Ended, detached.Task) == detached.Task) {
        RunTrace.Write("run", "The client detached from the managed server");
        server.Detach(attachment);
        await attachment.Ended;
        return 0;
      }

      return await attachment.Ended ?? 0;
    }
    finally {
      ended.Cancel();
    }
  }

  private static async Task Forward(
      Invocation invocation, WorkspaceServer server, CancellationToken ended) {
    using Stream input = invocation.OpenStandardInput();
    byte[] buffer = new byte[4096];
    try {
      while (true) {
        int read = await input.ReadAsync(buffer, ended);
        if (read == 0) {
          if (invocation.InputIsConsole) {
            continue;
          }

          return;
        }

        server.Send(buffer[..read]);
      }
    }
    catch (Exception ex)
        when (ex is IOException or ObjectDisposedException or OperationCanceledException) {
      RunTrace.Write("run", $"No more input for the managed server: {ex.Message}");
    }
  }
}
