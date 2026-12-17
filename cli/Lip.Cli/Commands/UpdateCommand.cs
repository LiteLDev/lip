using System.ComponentModel;
using Lip.Cli.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.PublicApi;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class UpdateCommand(LipClient lipClient, IUserInteraction userInteraction) : AsyncCommand<UpdateCommand.Settings> {
  private readonly LipClient _lipClient = lipClient;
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

  public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken) {
    // lip update changes the game only in the setup of a pack, without asking
    // (prot/lip-update.1.scd, "Updating a pack").
    LipClients.UseOptions(
        _lipClient, settings.AcceptRosettaLicense, settings.Yes, GameConsent.Always);
    OperationSession session = new();
    if (!settings.DryRun) {
      await LipClients.ConfirmLeftOut(_lipClient, client => client.Update(
          settings.Packages, dryRun: true, cancellationToken, session,
          noHooks: settings.NoHooks));
    }

    await _lipClient.Update(
        settings.Packages,
        settings.DryRun,
        cancellationToken,
        session,
        noHooks: settings.NoHooks,
        assumeYes: settings.Yes);
    if (settings.DryRun) {
      await _userInteraction.PrintInfo("Dry run: nothing was changed.");
    } else {
      await _userInteraction.PrintSuccess("Packages updated successfully.");
    }
    return 0;
  }
}
