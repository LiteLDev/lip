using System.Buffers;
using System.IO.Abstractions;

namespace Lip.Sdk.Infrastructure;

/// Immutable content that several readers read at once, each at a position of its own.
internal abstract class Blob : IDisposable {
  public abstract long Length { get; }

  public abstract int Read(Span<byte> buffer, long offset);

  /// A seekable stream of the content, or of the part of it from offset.
  public Stream Open(long offset = 0, long? length = null) =>
      new BlobStream(this, offset, length ?? Length - offset);

  public async Task<byte[]> ToArrayAsync(CancellationToken cancellationToken = default) {
    if (this is MemoryBlob memory) {
      return memory.Bytes;
    }

    byte[] bytes = new byte[Length];
    await using Stream stream = Open();
    await stream.ReadExactlyAsync(bytes, cancellationToken);
    return bytes;
  }

  /// Whether the content was released with the operation that held it.
  public virtual bool Released => false;

  public virtual void Dispose() { }
}

internal sealed class MemoryBlob(byte[] bytes) : Blob {
  public byte[] Bytes { get; } = bytes;

  public override long Length => Bytes.Length;

  public override int Read(Span<byte> buffer, long offset) {
    if (offset >= Bytes.Length) {
      return 0;
    }

    ReadOnlySpan<byte> rest = Bytes.AsSpan((int)offset);
    int count = Math.Min(rest.Length, buffer.Length);
    rest[..count].CopyTo(buffer);
    return count;
  }
}

/// A part of another blob, which stays open when this one is disposed.
internal sealed class WindowBlob(Blob inner, long start, long length) : Blob {
  public override long Length => length;

  public override int Read(Span<byte> buffer, long offset) => offset >= length
      ? 0
      : inner.Read(buffer[..(int)Math.Min(buffer.Length, length - offset)], start + offset);
}

/// Content in a file held open.
internal sealed class FileBlob : Blob {
  private readonly Stream _stream;
  private readonly Lock _gate = new();
  private readonly Action? _release;
  private volatile bool _released;

  public FileBlob(Stream stream, Action? release = null) {
    _stream = stream;
    _release = release;
    Length = stream.Length;
  }

  public override long Length { get; }

  public override int Read(Span<byte> buffer, long offset) {
    lock (_gate) {
      _stream.Position = offset;
      return _stream.Read(buffer);
    }
  }

  public override bool Released => _released;

  public override void Dispose() {
    _released = true;
    _stream.Dispose();
    _release?.Invoke();
  }
}

/// A seekable, read-only stream over a part of a blob.
internal sealed class BlobStream(Blob blob, long start, long length) : Stream {
  private long _position;

  public override bool CanRead => true;
  public override bool CanSeek => true;
  public override bool CanWrite => false;
  public override long Length => length;

  public override long Position {
    get => _position;
    set {
      ArgumentOutOfRangeException.ThrowIfNegative(value);
      _position = value;
    }
  }

  public override int Read(Span<byte> buffer) {
    long left = length - _position;
    if (left <= 0 || buffer.IsEmpty) {
      return 0;
    }

    int read = blob.Read(buffer[..(int)Math.Min(buffer.Length, left)], start + _position);
    _position += read;
    return read;
  }

  public override int Read(byte[] buffer, int offset, int count) =>
      Read(buffer.AsSpan(offset, count));

  public override ValueTask<int> ReadAsync(
      Memory<byte> buffer, CancellationToken cancellationToken = default) =>
      cancellationToken.IsCancellationRequested
          ? ValueTask.FromCanceled<int>(cancellationToken)
          : ValueTask.FromResult(Read(buffer.Span));

  public override Task<int> ReadAsync(
      byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
      ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

  public override long Seek(long offset, SeekOrigin origin) => Position = origin switch {
    SeekOrigin.Begin => offset,
    SeekOrigin.Current => _position + offset,
    _ => length + offset,
  };

  public override void Flush() { }
  public override void SetLength(long value) => throw new NotSupportedException();
  public override void Write(byte[] buffer, int offset, int count) =>
      throw new NotSupportedException();
}

/// Keeps the content of an operation: small content in memory, large content in files, which
/// are &lt;N&gt;.tmp files of the cache directory (protocol/lip-userspace.7.scd, "Cache") deleted
/// when they are closed.
internal sealed class BlobStore(IFileSystem fs, string cacheDirectory) {
  public const long DefaultLargeFrom = 8L << 20;

  /// Content of at least this many bytes is kept in a file.
  public long LargeFrom { get; init; } = DefaultLargeFrom;

  /// Content smaller than this stays in memory even beyond the budget.
  public long SpillFrom { get; init; } = 64L << 10;

  /// How much extracted content one operation keeps in memory.
  public long MemoryBudget { get; init; } = 64L << 20;

  private readonly IFileSystem _fs = fs;
  private readonly string _directory = cacheDirectory;

  /// The store of the calling flow, or null outside an operation.
  public static BlobStore? Current => OperationScope.Current?.Store;

  /// Opens an existing file for reading so that others may read, replace or delete it meanwhile.
  public static Stream OpenShared(IFileSystem fs, string path) => fs.FileStream.New(
      path, FileMode.Open, FileAccess.Read,
      FileShare.ReadWrite | FileShare.Delete, bufferSize: 1, FileOptions.RandomAccess);

  /// A new temporary file of the cache directory, deleted when closed.
  public (string Path, Stream Stream) CreateTemporary() {
    _fs.Directory.CreateDirectory(_directory);
    string path = _fs.Path.Join(_directory, $"{Guid.NewGuid():N}.tmp");
    if (_fs is FileSystem) {
      return (path, _fs.FileStream.New(
          path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete,
          bufferSize: 81920, FileOptions.DeleteOnClose));
    }

    return (path, _fs.FileStream.New(
        path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete));
  }

  /// The content written to a temporary file, held until the operation ends.
  public Blob Seal((string Path, Stream Stream) temporary) {
    temporary.Stream.Flush();
    return Hold(new FileBlob(temporary.Stream, _fs is FileSystem ? null : () => {
      try {
        _fs.File.Delete(temporary.Path);
      }
      catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
        RunTrace.Write("cache", $"Cannot delete {temporary.Path}: {ex.Message}");
      }
    }));
  }

  public void Discard((string Path, Stream Stream) temporary) {
    try {
      temporary.Stream.Dispose();
      if (_fs is not FileSystem) {
        _fs.File.Delete(temporary.Path);
      }
    }
    catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
      RunTrace.Write("cache", $"Cannot delete {temporary.Path}: {ex.Message}");
    }
  }

  public static T Hold<T>(T resource) where T : IDisposable =>
      OperationScope.Current is { } scope ? scope.Hold(resource) : resource;

  /// Copies content into a blob: into memory while it is small (and, with budget, fits the
  /// memory budget of the operation), otherwise into a temporary file. Without a store, always
  /// into memory.
  public static async Task<Blob> CopyAsync(
      Stream content, long? expected = null, bool budget = false,
      CancellationToken cancellationToken = default) {
    OperationScope? scope = OperationScope.Current;
    BlobStore? store = scope?.Store;
    long limit = store?.LargeFrom ?? long.MaxValue;
    if (store is not null && budget && expected is long size) {
      budget = false;
      if (size < limit && !scope!.Reserve(size) && size >= store.SpillFrom) {
        limit = 0;
      }
    }

    if (expected >= limit) {
      limit = 0;
    }

    using SpillStream spill = new(store, limit, expected ?? 0);
    byte[] buffer = ArrayPool<byte>.Shared.Rent(81920);
    try {
      int read;
      while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0) {
        await spill.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
      }
    }
    finally {
      ArrayPool<byte>.Shared.Return(buffer);
    }

    if (store is not null && budget && spill.InMemory && !scope!.Reserve(spill.Length)
        && spill.Length >= store.SpillFrom) {
      spill.Spill();
    }

    return spill.Seal();
  }
}

/// A writable, seekable stream that keeps what is written in memory up to limit bytes and in a
/// temporary file beyond.
internal sealed class SpillStream(BlobStore? store, long limit, long expected = 0) : Stream {
  private MemoryStream? _memory = new(expected > 0 && expected < limit && expected <= 16 << 20
      ? (int)expected
      : 0);
  private (string Path, Stream Stream)? _file;

  private Stream Inner => _memory ?? _file!.Value.Stream;

  public bool InMemory => _memory is not null;

  public override bool CanRead => true;
  public override bool CanSeek => true;
  public override bool CanWrite => true;
  public override long Length => Inner.Length;

  public override long Position {
    get => Inner.Position;
    set => Inner.Position = value;
  }

  public void Spill() {
    if (_memory is null || store is null) {
      return;
    }

    _file = store.CreateTemporary();
    _file.Value.Stream.Write(_memory.GetBuffer(), 0, (int)_memory.Length);
    _file.Value.Stream.Position = _memory.Position;
    _memory = null;
  }

  /// The content written, as a blob.
  public Blob Seal() {
    if (_memory is not null) {
      return new MemoryBlob(_memory.Length == _memory.Capacity && _memory.Length > 0
          ? _memory.GetBuffer()
          : _memory.ToArray());
    }

    (string, Stream) file = _file!.Value;
    _file = null;
    _memory = new MemoryStream();
    return store!.Seal(file);
  }

  private void Grow(int count) {
    if (_memory is not null && store is not null && _memory.Position + count >= limit) {
      Spill();
    }
  }

  public override void Write(byte[] buffer, int offset, int count) {
    Grow(count);
    Inner.Write(buffer, offset, count);
  }

  public override void Write(ReadOnlySpan<byte> buffer) {
    Grow(buffer.Length);
    Inner.Write(buffer);
  }

  public override ValueTask WriteAsync(
      ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) {
    Grow(buffer.Length);
    return Inner.WriteAsync(buffer, cancellationToken);
  }

  public override Task WriteAsync(
      byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
      WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

  public override int Read(byte[] buffer, int offset, int count) => Inner.Read(buffer, offset, count);
  public override long Seek(long offset, SeekOrigin origin) => Inner.Seek(offset, origin);
  public override void SetLength(long value) => Inner.SetLength(value);
  public override void Flush() => Inner.Flush();

  protected override void Dispose(bool disposing) {
    if (disposing && _file is { } file) {
      _file = null;
      _memory = new MemoryStream();
      store!.Discard(file);
    }

    base.Dispose(disposing);
  }
}
