namespace Lip.Sdk.Host;

/// Read-only archive interface exchanged between the SDK and host interfaces
/// (protocol/lip-sdk.3.scd, "host").
public interface IArchiveReader : IDisposable {
  IReadOnlyList<string> Files();

  Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default);
}
