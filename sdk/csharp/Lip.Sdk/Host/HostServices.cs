namespace Lip.Sdk.Host;

/// The bundle of host interfaces passed to SDK operations (protocol/lip-sdk.3.scd, "host", Host;
/// spelled HostServices in C# so it does not collide with namespace Lip.Sdk.Host).
public sealed record HostServices(
    IEnvironment Environment,
    IGameProvider? GameProvider = null,
    ICommandRunner? CommandRunner = null,
    IReporter? Reporter = null,
    IConfirmer? Confirmer = null,
    IAssetHandler? AssetHandler = null,
    ISourceProvider? SourceProvider = null,
    IConfigProvider? ConfigProvider = null);
