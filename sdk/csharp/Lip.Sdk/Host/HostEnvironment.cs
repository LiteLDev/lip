namespace Lip.Sdk;

/// What the SDK knows of the system through its host (protocol/lip-sdk.3.scd, "Host"; spelled
/// HostEnvironment in C# so it does not collide with System.Environment). Transport sends every HTTP
/// request of the SDK and chooses its proxy; the SDK does not dispose it.
public sealed record HostEnvironment(
    string AppName,
    string UserAgent,
    string CacheDir,
    HttpMessageHandler Transport);
