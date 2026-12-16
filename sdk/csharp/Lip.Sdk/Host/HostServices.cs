namespace Lip.Sdk.Host;

/// The host interfaces that a client of the SDK (PublicApi.LipClient) is created with
/// (prot/lip-sdk.3.scd, "Host interfaces"); the environment is HostEnvironment.Current.
/// CommandRunner runs the hook commands; GameProvider installs the game; Reporter and Confirmer
/// tell and ask the user.
public sealed record HostServices(ICommandRunner CommandRunner) {
  public IGameProvider? GameProvider { get; init; }

  public IReporter? Reporter { get; init; }

  public IConfirmer? Confirmer { get; init; }
}
