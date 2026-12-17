using System.ComponentModel;
using System.Text.Json;
using Lip.Cli.Host;
using Lip.Sdk.Config;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class ConfigListCommand(LipWorkspace workspace, CommandOutput output)
    : AsyncCommand<ConfigListCommand.Settings> {
  private readonly CommandOutput _output = output;
  private readonly LipWorkspace _workspace = workspace;

  public class Settings : CommandSettings {
    [CommandOption("--workspace")]
    [Description("Use the configuration of the workspace (.lip/config.toml) instead of the user's")]
    public bool Workspace { get; init; }

    [CommandOption("--json")]
    [Description("Output as JSON")]
    public bool Json { get; init; }
  }

  public static string Describe(string? value) =>
      value switch {
        null => "[grey](not set)[/]",
        "" => "[grey](empty)[/]",
        _ => Markup.Escape(value),
      };

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    IReadOnlyList<Setting> list = await _workspace.ConfigStore.ListAsync(
        settings.Workspace ? Scope.Workspace : Scope.User, cancellationToken);
    IDictionary<string, string?> config = list.ToDictionary(s => s.Key, s => s.Value);

    if (settings.Json) {
      _output.Out.WriteLine(JsonSerializer.Serialize(
          config,
          CliJsonContext.TypeInfo<IDictionary<string, string?>>(CliJsonContext.Indented)));
    } else {
      Table table = new();
      table.AddColumn("Key");
      table.AddColumn("Value");
      foreach (Setting setting in list) {
        table.AddRow(Markup.Escape(setting.Key), Describe(setting.Value));
      }

      _output.Console.Write(table);
    }

    return 0;
  }
}
