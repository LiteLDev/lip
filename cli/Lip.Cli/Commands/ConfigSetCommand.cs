using System.ComponentModel;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Config;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class ConfigSetCommand(LipWorkspace workspace, IUserInteraction userInteraction)
    : AsyncCommand<ConfigSetCommand.Settings> {
  private readonly LipWorkspace _workspace = workspace;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
    [CommandArgument(0, "<KEY>")]
    [Description("The configuration key to set")]
    public required string Key { get; init; }

    [CommandArgument(1, "<VALUE>")]
    [Description("The value to set")]
    public required string Value { get; init; }

    [CommandOption("--workspace")]
    [Description("Use the configuration of the workspace (.lip/config.toml) instead of the user's")]
    public bool Workspace { get; init; }
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    await _workspace.ConfigStore.SetAsync(
        settings.Workspace ? Scope.Workspace : Scope.User,
        settings.Key,
        settings.Value,
        cancellationToken);
    await _userInteraction.PrintSuccess($"Config key '{settings.Key}' set to '{settings.Value}'.");
    return 0;
  }
}
