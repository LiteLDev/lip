using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Sdk;
using Lip.Sdk.Ids;
using Lip.Sdk.PackageFile;
using Spectre.Console.Cli;

namespace Lip.Cli.Commands;

public class PkgInitCommand(LipWorkspace workspace, IUserInteraction userInteraction)
    : AsyncCommand<PkgInitCommand.Settings> {
  private readonly LipWorkspace _workspace = workspace;
  private readonly IUserInteraction _userInteraction = userInteraction;

  public class Settings : CommandSettings {
  }

  public override async Task<int> ExecuteAsync(
      CommandContext context, Settings settings, CancellationToken cancellationToken) {
    string path = _workspace.FileSystem.Path.Join(_workspace.WorkspaceRoot, "lip.toml");
    if (_workspace.FileSystem.Directory.Exists(path) || _workspace.FileSystem.File.Exists(path)) {
      throw new LipException(
          ErrorCodes.PkgInvalidArgument,
          $"lip.toml already exists in {_workspace.WorkspaceRoot}, and lip pkg init does not"
          + " replace it.");
    }

    string id = await _userInteraction.AskValid(
        "the package id of the package (a Go module path, e.g. github.com/owner/repo)",
        answer => Ids.IsValidId(answer)
            ? null
            : $"'{answer}' is not a valid package id (expected a Go module path like github.com/owner/repo).");
    await PackageFile.InitAsync(_workspace.WorkspaceRoot, new InitOptions(id), cancellationToken);
    await _userInteraction.PrintSuccess("Created lip.toml.");
    return 0;
  }
}
