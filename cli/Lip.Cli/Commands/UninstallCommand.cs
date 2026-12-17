using System.ComponentModel;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Engine;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class UninstallCommand(LipWorkspace workspace, IUserInteraction userInteraction)
    : AsyncCommand<UninstallCommand.Settings> {
  private readonly LipWorkspace _workspace = workspace;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
    [CommandArgument(0, "<PACKAGES>")]
    [Description("The packages to uninstall: a package name, or the path[[#variant]] it was installed"
        + " from. The game is no package: lip uninstall leaves it, its files and its record")]
    public required string[] Packages { get; init; }

    [CommandOption("--accept-rosetta-license")]
    [Description("Accept the license of Rosetta 2 without being asked, when lip installs it"
        + " on a Mac with Apple silicon to run the server")]
    public bool AcceptRosettaLicense { get; init; }

    [CommandOption("--no-hooks")]
    [Description("Run no hook command of the packages")]
    public bool NoHooks { get; init; }

    [CommandOption("-y|--yes")]
    [Description("Run the hook commands of the packages without asking, also those you have not"
        + " let run before")]
    public bool Yes { get; init; }

    [CommandOption("-n|--dry-run")]
    [Description("Run without making any changes")]
    public bool DryRun { get; init; }
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    LipClients.UseOptions(_workspace, settings.AcceptRosettaLicense, settings.Yes);
    Engine engine = await _workspace.OpenEngineAsync(cancellationToken);
    bool ignoreScripts = await _workspace.IgnoreScriptsAsync(settings.NoHooks, cancellationToken);
    using IDisposable? tx = settings.DryRun ? null : Invocation.Current.EnterTransaction();
    await engine.UninstallAsync(
        settings.Packages,
        new OperationOptions(settings.DryRun, ignoreScripts),
        cancellationToken);
    if (settings.DryRun) {
      await _userInteraction.PrintInfo("Dry run: nothing was changed.");
    } else {
      await _userInteraction.PrintSuccess("Packages uninstalled successfully.");
    }

    return 0;
  }
}
