using System.ComponentModel;
using System.Text.Json;
using Lip.Cli.Host;
using Lip.Sdk.Engine;
using Lip.Sdk.Ids;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class ListCommand(LipWorkspace workspace, CommandOutput output)
    : AsyncCommand<ListCommand.Settings> {
  private readonly CommandOutput _output = output;
  private readonly LipWorkspace _workspace = workspace;

  internal sealed record Installed(
      IEnumerable<string> ExplicitInstalled, IEnumerable<string> ImplicitInstalled);

  public class Settings : CommandSettings {
    [CommandOption("--json")]
    [Description("Output as JSON")]
    public bool Json { get; init; }
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    Engine engine = await _workspace.OpenEngineAsync(cancellationToken);
    InstalledList packages = await engine.ListAsync(cancellationToken);

    if (settings.Json) {
      _output.Out.WriteLine(JsonSerializer.Serialize(
          new Installed(packages.Explicit, packages.Implicit),
          CliJsonContext.TypeInfo<Installed>(CliJsonContext.Indented)));
    } else {
      Tree explicitTree = new("User-Requested");
      foreach (string package in packages.Explicit) {
        explicitTree.AddNode(Ids.DisplayId(package));
      }

      if (packages.Explicit.Count == 0) {
        explicitTree.AddNode("[grey italic]None[/]");
      }

      Tree implicitTree = new("Dependencies");
      foreach (string package in packages.Implicit) {
        implicitTree.AddNode(Ids.DisplayId(package));
      }

      if (packages.Implicit.Count == 0) {
        implicitTree.AddNode("[grey italic]None[/]");
      }

      _output.Console.Write(explicitTree);
      _output.Console.Write(implicitTree);
    }

    return 0;
  }
}
