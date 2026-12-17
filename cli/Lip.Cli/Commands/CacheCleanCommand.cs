using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Engine;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class CacheCleanCommand(LipWorkspace workspace, IUserInteraction userInteraction)
    : AsyncCommand<CacheCleanCommand.Settings> {
  private readonly LipWorkspace _workspace = workspace;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    Engine engine = await _workspace.OpenEngineAsync(cancellationToken);
    await engine.CacheCleanAsync(cancellationToken);
    await _userInteraction.PrintSuccess("Cache cleaned successfully.");
    return 0;
  }
}
