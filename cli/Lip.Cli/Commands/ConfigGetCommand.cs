using System.ComponentModel;
using System.Text.Json;
using Lip.Cli.Host;
using Lip.Sdk.Config;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class ConfigGetCommand(LipWorkspace workspace, CommandOutput output)
    : AsyncCommand<ConfigGetCommand.Settings> {
  private readonly CommandOutput _output = output;
  private readonly LipWorkspace _workspace = workspace;

  public class Settings : CommandSettings {
    [CommandArgument(0, "<KEY>")]
    [Description("The configuration key to get")]
    public required string Key { get; init; }

    [CommandOption("--workspace")]
    [Description("Use the configuration of the workspace (.lip/config.toml) instead of the user's")]
    public bool Workspace { get; init; }

    [CommandOption("--json")]
    [Description("Output as JSON")]
    public bool Json { get; init; }
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    string? value = await _workspace.ConfigStore.GetAsync(
        settings.Workspace ? Scope.Workspace : Scope.User, settings.Key, cancellationToken);

    if (settings.Json) {
      _output.Out.WriteLine(JsonSerializer.Serialize(
          value, CliJsonContext.TypeInfo<string?>(CliJsonContext.Compact)));
    } else {
      Table table = new();
      table.AddColumn("Key");
      table.AddColumn("Value");
      table.AddRow(Markup.Escape(settings.Key), ConfigListCommand.Describe(value));
      _output.Console.Write(table);
    }

    return 0;
  }
}
