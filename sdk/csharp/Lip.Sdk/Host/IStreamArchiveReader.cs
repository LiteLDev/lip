namespace Lip.Sdk;

/// Optional IArchiveReader that gives the content of a file as a stream of the bytes OpenAsync
/// returns; the caller disposes it (protocol/lip-sdk.3.scd, "Host interfaces").
public interface IStreamArchiveReader : IArchiveReader {
  Task<Stream> OpenStreamAsync(string file, CancellationToken cancellationToken = default);
}
