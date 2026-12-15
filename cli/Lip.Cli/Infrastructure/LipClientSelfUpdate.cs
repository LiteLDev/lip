using Flurl;
using Lip.Core.Git;
using Lip.Core.Infrastructure;
using Lip.Core.PublicApi;
using Semver;

namespace Lip.Cli.Infrastructure;

/// lip self-update (protocol/lip-self-update.md) for a client of the SDK, which the lip CLI alone
/// has: it replaces the lip that runs.
public static class LipClientSelfUpdate {
  extension(LipClient client) {
    /// Checks for, or installs, the latest release of lip newer than running
    /// (protocol/lip-self-update.md). In a Debug build only, the releases are those of the
    /// repository at LIP_SELF_UPDATE_REPOSITORY when it is set, to test lip against a fake
    /// release; a Release build, which is what lip is released as, has no such hook.
    public async Task<SelfUpdateResult> SelfUpdate(SemVersion running, bool checkOnly) {
      string? githubProxyValue = await client.EffectiveGithubProxy();
      Url? githubProxy =
          string.IsNullOrEmpty(githubProxyValue) ? null : Url.Parse(githubProxyValue);
#if DEBUG
      string? repository =
          Invocation.Current.GetEnvironmentVariable("LIP_SELF_UPDATE_REPOSITORY");
#else
      string? repository = null;
#endif
      SelfUpdater updater = new(
          client.FileSystem,
          new FileDownloader(client.UserInteraction, githubProxy),
          new GitRemoteClient(githubProxy),
          new ShellInstallerStarter(),
          SelfUpdateHost.Current,
          string.IsNullOrEmpty(repository) ? null : Url.Parse(repository));
      SelfUpdateResult result = await updater.Run(running, checkOnly);
      if (result.Outcome is SelfUpdateOutcome.Replaced or SelfUpdateOutcome.InstallerStarted) {
        Invocation.Current.LipReplaced = true;
      }

      return result;
    }
  }
}
