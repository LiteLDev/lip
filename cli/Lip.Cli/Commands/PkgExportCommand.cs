using System.ComponentModel;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Modpack;
using Lip.Sdk.PublicApi;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

/// lip pkg export (prot/lip-pkg.1.scd, "lip pkg export").
public class PkgExportCommand(LipClient lipClient, IUserInteraction userInteraction)
    : AsyncCommand<PkgExportCommand.Settings> {
  private readonly LipClient _lipClient = lipClient;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
    [CommandArgument(0, "[FILE]")]
    [Description("The modpack file to write; by default <name>-<version>.mcmodpack here")]
    public string? File { get; init; }

    [CommandOption("--id <ID>")]
    [Description("The package id of the modpack; by default modpack.local/<folder name>")]
    public string? Id { get; init; }

    [CommandOption("--version <VERSION>")]
    [Description("The version of the modpack; by default 1.0.0")]
    public string? Version { get; init; }

    [CommandOption("--name <NAME>")]
    [Description("The name of the modpack; by default the name of the folder")]
    public string? Name { get; init; }

    [CommandOption("--no-worlds")]
    [Description("Leave the worlds out of the modpack")]
    public bool NoWorlds { get; init; }

    [CommandOption("-n|--dry-run")]
    [Description("Show what the modpack would share without writing it")]
    public bool DryRun { get; init; }
  }

  public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken) {
    string path = await _lipClient.ExportModpack(
        new ModpackOptions(settings.Id, settings.Version, settings.Name, settings.NoWorlds),
        settings.File,
        settings.DryRun);
    await _userInteraction.PrintSuccess(settings.DryRun
        ? $"Would write the modpack {path}."
        : $"Wrote the modpack {path}. Install it elsewhere with 'lip install <path to it>'.");
    return 0;
  }
}
