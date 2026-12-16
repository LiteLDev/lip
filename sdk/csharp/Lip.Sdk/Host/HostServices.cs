using Lip.Sdk.Infrastructure;

namespace Lip.Sdk.Host;

/// The host interfaces that a client of the SDK (PublicApi.LipClient) is created with
/// (prot/lip-sdk.3.scd, "Host interfaces"); the environment is HostEnvironment.Current.
/// CommandRunner runs the hook commands. SystemPreparer, given the downloader of a command
/// (which honours github_proxy), prepares the system before hook commands run; without it,
/// nothing is prepared. GameProvider installs the game; Reporter and Confirmer tell and ask the
/// user.
public sealed record HostServices(ICommandRunner CommandRunner) {
  public Func<IFileDownloader, ISystemPreparer>? SystemPreparer { get; init; }

  public IGameProvider? GameProvider { get; init; }

  public IReporter? Reporter { get; init; }

  public IConfirmer? Confirmer { get; init; }
}
