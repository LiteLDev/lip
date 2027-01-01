using System.IO.Abstractions;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod;

namespace Lip.Sdk.Internal.Sources;

/// An archive that LipClient opens; owned is disposed with it.
internal sealed class OpenedArchive(ISource inner, IDisposable? owned = null) : IStreamArchiveReader {
  private bool _disposed;

  public IReadOnlyList<string> Files() {
    ObjectDisposedException.ThrowIf(_disposed, this);
    try {
      return [.. inner.Keys];
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgInvalidPackage, ex.Message, ex);
    }
  }

  public async Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
    await using Stream stream = await OpenStreamAsync(file, cancellationToken);
    try {
      return await ArchiveStreams.ReadAll(stream, cancellationToken);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading archive entry was cancelled.", ex);
    }
    catch (Exception ex) when (ex is not LipException) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  public async Task<Stream> OpenStreamAsync(
      string file, CancellationToken cancellationToken = default) {
    ObjectDisposedException.ThrowIf(_disposed, this);
    cancellationToken.ThrowIfCancellationRequested();
    try {
      return await inner.OpenRead(file);
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "Reading archive entry was cancelled.", ex);
    }
    catch (ArgumentException ex) {
      throw new LipException(ErrorCodes.PkgLocalNotFound, ex.Message, ex);
    }
    catch (LipException) {
      throw;
    }
    catch (Exception ex) {
      throw new LipException(ErrorCodes.PkgOperationFailed, ex.Message, ex);
    }
  }

  public void Dispose() {
    _disposed = true;
    owned?.Dispose();
  }
}

/// Reads the files of archives exchanged with the host (protocol/lip-sdk.3.scd, "Host interfaces").
internal static class ArchiveStreams {
  /// The content of a file of a host's archive: through OpenStreamAsync when it has that.
  public static async Task<Stream> Open(
      IArchiveReader archive, string file, CancellationToken cancellationToken) =>
      archive is IStreamArchiveReader streams
          ? await streams.OpenStreamAsync(file, cancellationToken)
          : new MemoryStream(await archive.OpenAsync(file, cancellationToken), writable: false);

  public static async Task<byte[]> ReadAll(Stream stream, CancellationToken cancellationToken) {
    using MemoryStream ms = stream.CanSeek && stream.Length <= Array.MaxLength
        ? new MemoryStream((int)stream.Length)
        : new MemoryStream();
    await stream.CopyToAsync(ms, cancellationToken);
    return ms.Length == ms.Capacity ? ms.GetBuffer() : ms.ToArray();
  }
}

/// Adapts an internal ISource to the public IArchiveReader.
internal sealed class SourceArchiveReader(ISource inner, IReadOnlyList<string>? files = null)
    : IStreamArchiveReader {
  private readonly ISource _inner = inner;
  private readonly IReadOnlyList<string> _files = files ?? [.. inner.Keys];

  /// The source that this reader gives.
  public ISource Inner => _inner;

  public IReadOnlyList<string> Files() => _files;

  public async Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    await using Stream stream = await _inner.OpenRead(file);
    return await ArchiveStreams.ReadAll(stream, cancellationToken);
  }

  public Task<Stream> OpenStreamAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    return _inner.OpenRead(file);
  }

  public void Dispose() { }
}

/// Adapts a host IArchiveReader to the internal ISource interface.
internal sealed class ArchiveReaderSource(IArchiveReader inner) : ISource {
  private readonly IArchiveReader _inner = inner;

  public IEnumerable<string> Keys => _inner.Files();

  public Task<Stream> OpenRead(string key) =>
      ArchiveStreams.Open(_inner, key, OperationScope.Token);
}

/// A composite ISource combining an explicit manifest with optional additional archive files.
internal sealed class ProvidedPackageSource(byte[] manifest, IArchiveReader? archive) : ISource {
  private readonly byte[] _manifest = manifest;
  private readonly IArchiveReader? _archive = archive;

  public IEnumerable<string> Keys {
    get {
      yield return Mcmod.PackageFormat.FileName;
      if (_archive is null) {
        yield break;
      }

      foreach (string file in _archive.Files()) {
        if (!string.Equals(file, Mcmod.PackageFormat.FileName, StringComparison.Ordinal)) {
          yield return file;
        }
      }
    }
  }

  public async Task<Stream> OpenRead(string key) {
    if (string.Equals(key, Mcmod.PackageFormat.FileName, StringComparison.Ordinal)) {
      return new MemoryStream(_manifest, writable: false);
    }

    if (_archive is null) {
      throw new FileNotFoundException($"The package has no file '{key}'.");
    }

    return await ArchiveStreams.Open(_archive, key, OperationScope.Token);
  }
}
