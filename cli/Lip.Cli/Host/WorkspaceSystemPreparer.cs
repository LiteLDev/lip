using System.IO.Abstractions;
using Lip.Cli.Infrastructure;

namespace Lip.Cli.Host;

/// Prepares the system as the commands of lip do (SystemDependencies), downloading what it
/// installs through the GitHub proxy that the user configuration gives
/// (protocol/config.toml.5.scd), as every download of a command does.
public sealed class WorkspaceSystemPreparer(
    IFileSystem fileSystem,
    IUserInteraction userInteraction,
    ConfigStore config) : ISystemPreparer {
  public async Task Prepare(
      string platform,
      string workspaceRoot,
      bool acceptRosettaLicense,
      CancellationToken cancellationToken) {
    LipEnvironment env = Invocation.Current.Environment;
    string proxy = await config.GetAsync(Scope.User, ConfigKeys.GithubProxy, cancellationToken)
        ?? env.AutomaticGithubProxy() ?? "";
    FileDownloader downloader = new(userInteraction, proxy, env.ForSdk);
    await SystemDependencies.Create(fileSystem, downloader, userInteraction)
        .Prepare(platform, workspaceRoot, acceptRosettaLicense, cancellationToken);
  }
}
