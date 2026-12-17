using System.ComponentModel;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Engine;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class UpdateCommand(LipWorkspace workspace, IUserInteraction userInteraction)
    : AsyncCommand<UpdateCommand.Settings> {
  private readonly LipWorkspace _workspace = workspace;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
    [CommandArgument(0, "[PACKAGES]")]
    [Description("The packages to update, in the forms install takes (default: every explicitly installed package, from the ref it was installed from)")]
    public string[] Packages { get; init; } = [];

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
    LipClients.UseOptions(
        _workspace, settings.AcceptRosettaLicense, settings.Yes, GameConsent.Always);
    Engine engine = await _workspace.OpenEngineAsync(cancellationToken);
    if (!settings.DryRun) {
      await LipClients.ConfirmLeftOutForPlanAsync(
          _workspace, engine, settings.Packages, update: true, cancellationToken);
    }

    bool ignoreScripts = await _workspace.IgnoreScriptsAsync(settings.NoHooks, cancellationToken);
    using IDisposable? tx = settings.DryRun ? null : Invocation.Current.EnterTransaction();
    await engine.UpdateAsync(
        settings.Packages,
        new OperationOptions(settings.DryRun, ignoreScripts),
        cancellationToken);
    if (settings.DryRun) {
      await _userInteraction.PrintInfo("Dry run: nothing was changed.");
    } else {
      await _userInteraction.PrintSuccess("Packages updated successfully.");
    }

    return 0;
  }
}
