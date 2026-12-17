namespace Lip.Sdk.Host;

/// The host interfaces that a client of the SDK (PublicApi.LipClient) or an engine
/// (Engine.EngineFactory.Open) is created with (prot/lip-sdk.3.scd, "host", Host; "Host
/// interfaces"). CommandRunner runs the hook commands; GameProvider installs the game; Reporter
/// and Confirmer tell and ask the user. Environment is the environment of the operations of an
/// engine; without it, and for a client, HostEnvironment.Current. The record is not named Host,
/// which is the name of its namespace.
public sealed record HostServices(ICommandRunner CommandRunner) {
  public IGameProvider? GameProvider { get; init; }

  public IReporter? Reporter { get; init; }

  public IConfirmer? Confirmer { get; init; }

  public IEnvironment? Environment { get; init; }
}
