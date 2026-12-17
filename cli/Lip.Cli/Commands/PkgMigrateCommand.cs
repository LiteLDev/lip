using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk.PackageFile;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class PkgMigrateCommand(LipWorkspace workspace, IUserInteraction userInteraction)
    : AsyncCommand<PkgMigrateCommand.Settings> {
  private readonly LipWorkspace _workspace = workspace;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    await PackageFile.MigrateAsync(
        _workspace.WorkspaceRoot, new UserInteractionAsker(_userInteraction), cancellationToken);
    await _userInteraction.PrintSuccess("Migrated tooth.json to lip.toml.");
    return 0;
  }

  private sealed class UserInteractionAsker(IUserInteraction ui) : IAsker {
    public string? AskValid(string question, Func<string, string?> validate) =>
        ui.AskValid(question, validate).GetAwaiter().GetResult();

    public void Note(string note) =>
        ui.PrintWarning(note).GetAwaiter().GetResult();
  }
}
