using Flurl;
using Lip.Cli.Host;
using Semver;

namespace Lip.Cli.Infrastructure;

/// lip self-update (protocol/lip-self-update.1.scd) for a LipWorkspace.
public static class LipClientSelfUpdate {
  extension(LipWorkspace workspace) {
    public async Task<SelfUpdateResult> SelfUpdate(SemVersion running, bool checkOnly) {
      LipHost host = await workspace.ConfiguredHostAsync();
      string githubProxy = host.Config!.GithubProxy;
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
      LipClient lip = new(host);
      SelfUpdater updater = new(
          workspace.FileSystem,
          new FileDownloader(workspace.UserInteraction, githubProxy, workspace.Host.Environment),
          (prefixes, ct) => lip.ListRefsAsync(gitUri, prefixes, ct),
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
