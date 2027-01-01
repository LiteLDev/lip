using Lip.Sdk.Internal.Versions;

namespace Lip.Sdk;

/// Remote source location and workspace environment passed to ISourceProvider
/// (protocol/lip-sdk.3.scd, "Host interfaces").
public sealed record SourceQuery(
    string Location,
    string Variant,
    string Side,
    string Platform,
    GameVersion? GameVersion = null);

/// One candidate version returned by ISourceProvider.ListVersionsAsync (protocol/lip-sdk.3.scd,
/// "Host interfaces").
public sealed record ProvidedVersion(string Version);

/// Synthetic package returned by ISourceProvider.ReadPackageAsync or ReadLocalAsync
/// (protocol/lip-sdk.3.scd, "Host interfaces").
public sealed record ProvidedPackage(
    byte[] Manifest,
    IArchiveReader? Archive = null,
    bool LocalStore = false,
    string? ContentType = null,
    string? Name = null);

/// Resolves third-party remote sources (such as CurseForge) and local content packages not
/// natively recognized by the core SDK (protocol/lip-sdk.3.scd, "Host interfaces").
public interface ISourceProvider {
  bool HandlesLocation(string location);

  Task<IReadOnlyList<ProvidedVersion>> ListVersionsAsync(
      SourceQuery query,
      CancellationToken cancellationToken);

  Task<ProvidedPackage> ReadPackageAsync(
      SourceQuery query,
      string version,
      CancellationToken cancellationToken);

  Task<ProvidedPackage?> ReadLocalAsync(
      string path,
      string side,
      string platform,
      CancellationToken cancellationToken);
}
