using System.ComponentModel;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Config;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class ConfigDeleteCommand(LipWorkspace workspace, IUserInteraction userInteraction)
    : AsyncCommand<ConfigDeleteCommand.Settings> {
  private readonly LipWorkspace _workspace = workspace;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
    [CommandArgument(0, "<KEY>")]
    [Description("The configuration key to delete")]
    public required string Key { get; init; }

    [CommandOption("--workspace")]
    [Description("Use the configuration of the workspace (.lip/config.toml) instead of the user's")]
    public bool Workspace { get; init; }
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    await _workspace.ConfigStore.DeleteAsync(
        settings.Workspace ? Scope.Workspace : Scope.User, settings.Key, cancellationToken);
    await _userInteraction.PrintSuccess($"Config key '{settings.Key}' deleted.");
    return 0;
  }
}
