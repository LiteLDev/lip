using System.IO.Abstractions;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Config;
using Lip.Sdk.Host;

namespace Lip.Cli.Host;

/// Prepares the system as the commands of lip do (SystemDependencies), downloading what it
/// installs through the GitHub proxy that the configuration of the workspace gives
/// (protocol/config.toml.5.scd), as every download of a command does.
public sealed class WorkspaceSystemPreparer(
    IFileSystem fileSystem,
    IUserInteraction userInteraction,
    IConfigProvider configProvider) : ISystemPreparer {
  public async Task Prepare(
      string platform,
      string workspaceRoot,
      bool acceptRosettaLicense,
      CancellationToken cancellationToken) {
    LipEnvironment env = Invocation.Current.Environment;
    HostServices host = new(
        env,
        Reporter: new UserInteractionReporter(userInteraction),
        ConfigProvider: configProvider);
    ConfigStore store = Config.Open(host, workspaceRoot);
    string? configured = await store.GetAsync(Scope.User, Config.GithubProxy, cancellationToken);
    string proxy = Config.EffectiveGithubProxy(
        configured, configured is not null, env.IsMainlandChina());
    FileDownloader downloader = new(userInteraction, proxy, env);
    await SystemDependencies.Create(fileSystem, downloader, userInteraction)
        .Prepare(platform, workspaceRoot, acceptRosettaLicense, cancellationToken);
  }
}
