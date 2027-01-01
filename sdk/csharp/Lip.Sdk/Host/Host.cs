namespace Lip.Sdk;

/// What a host gives to a LipClient (protocol/lip-sdk.3.scd, "Host"); every interface may be null.
public sealed record Host(
    HostEnvironment Environment,
    HostProfile Profile,
    HostConfig? Config = null,
    IGameProvider? GameProvider = null,
    ICommandRunner? CommandRunner = null,
    IReporter? Reporter = null,
    IConfirmer? Confirmer = null,
    IAssetHandler? AssetHandler = null,
    ISourceProvider? SourceProvider = null);
