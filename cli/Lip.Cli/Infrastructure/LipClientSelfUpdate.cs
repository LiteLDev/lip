using Flurl;
using Lip.Cli.Host;
using Lip.Sdk.Sources;
using Semver;

namespace Lip.Cli.Infrastructure;

/// lip self-update (protocol/lip-self-update.1.scd) for a LipWorkspace.
public static class LipClientSelfUpdate {
  extension(LipWorkspace workspace) {
    public async Task<SelfUpdateResult> SelfUpdate(SemVersion running, bool checkOnly) {
      string githubProxy = await workspace.EffectiveGithubProxyAsync();
#if DEBUG
      string? repository =
          Invocation.Current.GetEnvironmentVariable("LIP_SELF_UPDATE_REPOSITORY");
#else
      string? repository = null;
#endif
      Url repoUrl = string.IsNullOrEmpty(repository)
          ? SelfUpdater.DefaultRepository
          : Url.Parse(repository);
      Uri gitUri = new(repoUrl.ToString().TrimEnd('/') + ".git");
      GitRemote remote = new(gitUri, workspace.Host, githubProxy);
      SelfUpdater updater = new(
          workspace.FileSystem,
          new FileDownloader(workspace.UserInteraction, githubProxy, workspace.Host.Environment),
          (prefixes, ct) => remote.ListRefsAsync(prefixes, ct),
          new ShellInstallerStarter(),
          SelfUpdateHost.Current,
          repoUrl);
      SelfUpdateResult result = await updater.Run(running, checkOnly);
      if (result.Outcome is SelfUpdateOutcome.Replaced or SelfUpdateOutcome.InstallerStarted) {
        Invocation.Current.LipReplaced = true;
      }

      return result;
    }
  }
}
