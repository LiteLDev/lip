using System.IO.Abstractions;
using Lip.Sdk.Config;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Services;

namespace Lip.Cli.Host;

/// Prepares the system as the commands of lip do (SystemDependencies), downloading what it
/// installs through the GitHub proxy that the configuration of the workspace gives
/// (prot/config.toml.5.scd), as every download of a command does.
public sealed class WorkspaceSystemPreparer(
    IFileSystem fileSystem, IUserInteraction userInteraction) : ISystemPreparer {
  public async Task Prepare(
      string platform,
      string workspaceRoot,
      bool acceptRosettaLicense,
      CancellationToken cancellationToken) {
    string proxy = await new ConfigStore(fileSystem, userInteraction, () => workspaceRoot) {
      DryRun = true,
    }.EffectiveGithubProxyAsync(cancellationToken);
    FileDownloader downloader = new(
        userInteraction, string.IsNullOrEmpty(proxy) ? null : Flurl.Url.Parse(proxy));
    await SystemDependencies.Create(fileSystem, downloader, userInteraction)
        .Prepare(platform, workspaceRoot, acceptRosettaLicense, cancellationToken);
  }
}
