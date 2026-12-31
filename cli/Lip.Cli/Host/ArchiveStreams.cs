using System.IO.Abstractions;
using System.IO.Compression;
using Lip.Cli.Infrastructure;
using Lip.Cli.Internal;
using Lip.Sdk;
using Lip.Sdk.Host;

namespace Lip.Cli.Host;

/// Reading the files of archives as streams (IStreamArchiveReader), or whole from archives that
/// give no streams.
internal static class ArchiveStreams {
  public const int BufferSize = 81920;

  public static async Task<Stream> OpenContentAsync(
      this IArchiveReader reader, string file, CancellationToken ct) =>
      reader is IStreamArchiveReader streams
          ? await streams.OpenStreamAsync(file, ct)
          : new MemoryStream(await reader.OpenAsync(file, ct), writable: false);

  public static async Task<byte[]> ReadAllAsync(
      this IArchiveReader reader, string file, CancellationToken ct) {
    if (reader is not IStreamArchiveReader streams) {
      return await reader.OpenAsync(file, ct);
    }

    await using Stream stream = await streams.OpenStreamAsync(file, ct);
    return await ReadAllAsync(stream, -1, ct);
  }

  /// The rest of stream; length is its expected size, or negative when unknown.
  public static async Task<byte[]> ReadAllAsync(Stream stream, long length, CancellationToken ct) {
    if (length < 0 && stream.CanSeek) {
      length = stream.Length - stream.Position;
    }

    if (length is >= 0 and <= 64 << 20) {
      byte[] bytes = new byte[length];
      int filled = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, ct);
      if (filled < bytes.Length) {
        return bytes[..filled];
      }

      byte[] probe = new byte[1];
      if (await stream.ReadAsync(probe, ct) == 0) {
        return bytes;
      }

      using MemoryStream longer = new();
      longer.Write(bytes);
      longer.Write(probe);
      await stream.CopyToAsync(longer, BufferSize, ct);
      return longer.ToArray();
    }

    using MemoryStream all = new();
    await stream.CopyToAsync(all, BufferSize, ct);
    return all.ToArray();
  }
}

/// Where content too large to keep in memory goes: &lt;N&gt;.tmp files in the cache directory
/// (protocol/lip-userspace.7.scd, "Cache"), deleted when closed.
internal sealed record SpoolDirectory(IFileSystem FileSystem, string Path) {
  public const int MemoryLimit = 8 << 20;

  public Stream? TryCreate() {
    try {
      FileSystem.Directory.CreateDirectory(Path);
      return FileSystem.FileStream.New(
          CliCache.TemporaryPath(FileSystem, Path), FileMode.CreateNew, FileAccess.ReadWrite,
          FileShare.None, ArchiveStreams.BufferSize, FileOptions.DeleteOnClose);
    }
    catch (Exception ex) when (FileSystemHelpers.IsFileError(ex)) {
      RunTrace.Write("archive", $"Keeping content in memory: {ex.Message}");
      return null;
    }
  }
}

/// A seekable stream that keeps its content in memory up to SpoolDirectory.MemoryLimit and in
/// a temporary file beyond that.
internal sealed class SpoolStream(SpoolDirectory? directory) : Stream {
  private SpoolDirectory? _directory = directory;
  private Stream _inner = new MemoryStream();

  /// The content of source, positioned at its start.
  public static async Task<SpoolStream> CopyOfAsync(
      Stream source, SpoolDirectory? directory, CancellationToken ct) {
    SpoolStream spool = new(directory);
    try {
      await source.CopyToAsync(spool, ArchiveStreams.BufferSize, ct);
      spool.Position = 0;
      return spool;
    }
    catch {
      await spool.DisposeAsync();
      throw;
    }
  }

  public override bool CanRead => true;
  public override bool CanSeek => true;
  public override bool CanWrite => true;
  public override long Length => _inner.Length;

  public override long Position {
    get => _inner.Position;
    set => _inner.Position = value;
  }

  public override void Flush() => _inner.Flush();
  public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
  public override int Read(Span<byte> buffer) => _inner.Read(buffer);
  public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
  public override void SetLength(long value) => _inner.SetLength(value);

  public override void Write(byte[] buffer, int offset, int count) =>
      Write(buffer.AsSpan(offset, count));

  public override void Write(ReadOnlySpan<byte> buffer) {
    if (_directory is not null && _inner.Position + buffer.Length > SpoolDirectory.MemoryLimit) {
      Stream? file = _directory.TryCreate();
      _directory = null;
      if (file is not null) {
        MemoryStream memory = (MemoryStream)_inner;
        file.Write(memory.GetBuffer(), 0, (int)memory.Length);
        file.Position = memory.Position;
        _inner = file;
        memory.Dispose();
      }
    }

    _inner.Write(buffer);
  }

  public override void WriteByte(byte value) => Write([value]);

  protected override void Dispose(bool disposing) {
    if (disposing) {
      _inner.Dispose();
    }

    base.Dispose(disposing);
  }
}

/// A read-only base for streams over shared content.
internal abstract class ReadOnlyStream : Stream {
  public override bool CanRead => true;
  public override bool CanWrite => false;
  public override void Flush() { }
  public override void SetLength(long value) => throw new NotSupportedException();

  public override void Write(byte[] buffer, int offset, int count) =>
      throw new NotSupportedException();

  public override int ReadByte() {
    Span<byte> one = stackalloc byte[1];
    return Read(one) == 0 ? -1 : one[0];
  }

  public override int Read(byte[] buffer, int offset, int count) =>
      Read(buffer.AsSpan(offset, count));

  public abstract override int Read(Span<byte> buffer);

  public override Task<int> ReadAsync(
      byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
      ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

  public override ValueTask<int> ReadAsync(
      Memory<byte> buffer, CancellationToken cancellationToken = default) {
    if (cancellationToken.IsCancellationRequested) {
      return ValueTask.FromCanceled<int>(cancellationToken);
    }

    try {
      return ValueTask.FromResult(Read(buffer.Span));
    }
    catch (Exception ex) {
      return ValueTask.FromException<int>(ex);
    }
  }
}

/// Content that several readers use at once, closed when the last of them lets go.
internal sealed class SharedContent(Stream content, IDisposable? owner = null) : IDisposable {
  private int _users = 1;

  public Lock Gate { get; } = new();

  public Stream Content { get; } = content;

  public long Length { get; } = content.Length;

  /// Takes another share; false when the content is closed already.
  public bool TryRetain() {
    lock (Gate) {
      if (_users == 0) {
        return false;
      }

      _users++;
      return true;
    }
  }

  /// An independent view of the whole content.
  public Stream View() => TryRetain()
      ? new ViewStream(this)
      : throw new ObjectDisposedException(nameof(SharedContent));

  public void Dispose() {
    lock (Gate) {
      if (--_users == 0) {
        owner?.Dispose();
        Content.Dispose();
      }
    }
  }

  private sealed class ViewStream(SharedContent shared) : ReadOnlyStream {
    private long _position;
    private bool _disposed;

    public override bool CanSeek => true;
    public override long Length => shared.Length;

    public override long Position {
      get => _position;
      set {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        _position = value;
      }
    }

    public override long Seek(long offset, SeekOrigin origin) => Position = origin switch {
      SeekOrigin.Begin => offset,
      SeekOrigin.Current => _position + offset,
      _ => shared.Length + offset,
    };

    public override int Read(Span<byte> buffer) {
      lock (shared.Gate) {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_position >= shared.Length) {
          return 0;
        }

        shared.Content.Position = _position;
        int read = shared.Content.Read(buffer);
        _position += read;
        return read;
      }
    }

    protected override void Dispose(bool disposing) {
      if (disposing && !_disposed) {
        _disposed = true;
        shared.Dispose();
      }

      base.Dispose(disposing);
    }
  }
}

/// ZIP IStreamArchiveReader over a seekable stream, which it owns. Listing reads only the
/// directory of the archive; each file is extracted when it is read.
internal sealed class ZipArchiveReader : IStreamArchiveReader {
  private readonly SharedContent _content;
  private readonly Dictionary<string, ZipArchiveEntry> _entries;
  private readonly IReadOnlyList<string> _files;
  private readonly string _label;
  private int _disposed;

  private ZipArchiveReader(
      SharedContent content, Dictionary<string, ZipArchiveEntry> entries, string label) {
    _content = content;
    _entries = entries;
    _label = label;
    _files = [.. entries.Keys.Order(StringComparer.Ordinal)];
  }

  /// Opens the archive in stream, which is closed with the reader, or now when it is none.
  public static ZipArchiveReader Open(Stream stream, string label) {
    ZipArchive? zip = null;
    try {
      zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
      Dictionary<string, ZipArchiveEntry> entries = new(StringComparer.Ordinal);
      foreach (ZipArchiveEntry entry in zip.Entries) {
        string key = entry.FullName;
        if (key.EndsWith('/')) {
          continue;
        }

        if (key.Length == 0 || key.StartsWith('/') || key.Contains('\\')
            || key.Split('/').Contains("..")) {
          throw new LipException(
              ErrorCodes.PkgInvalidPackage,
              $"Archive '{label}' contains invalid entry path '{key}'.");
        }

        entries[key] = entry;
      }

      return new ZipArchiveReader(new SharedContent(stream, zip), entries, label);
    }
    catch (Exception ex) {
      stream.Dispose();
      if (ex is InvalidDataException) {
        throw Invalid(label, ex);
      }

      throw;
    }
  }

  /// Opens the archive that the file of outer holds. With detach, its content is copied, so
  /// that it outlives outer.
  public static async Task<ZipArchiveReader> OpenNestedAsync(
      IArchiveReader outer, string file, SpoolDirectory? spool, bool detach, CancellationToken ct) {
    Stream source = await outer.OpenContentAsync(file, ct);
    if (!detach && source.CanSeek) {
      return Open(source, file);
    }

    await using (source) {
      return Open(await SpoolStream.CopyOfAsync(source, spool, ct), file);
    }
  }

  /// Another share of the bytes of the whole archive.
  public SharedContent ShareWhole() => _content.TryRetain()
      ? _content
      : throw new ObjectDisposedException(nameof(ZipArchiveReader));

  public IReadOnlyList<string> Files() => _files;

  public async Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    ZipArchiveEntry entry = Find(file);
    await using Stream stream = OpenEntry(entry);
    return await ArchiveStreams.ReadAllAsync(stream, entry.Length, cancellationToken);
  }

  public Task<Stream> OpenStreamAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    return Task.FromResult(OpenEntry(Find(file)));
  }

  public void Dispose() {
    if (Interlocked.Exchange(ref _disposed, 1) == 0) {
      _content.Dispose();
    }
  }

  private static LipException Invalid(string label, Exception ex) => new(
      ErrorCodes.PkgInvalidPackage, $"Archive '{label}' is not a valid ZIP archive.", ex);

  private ZipArchiveEntry Find(string file) =>
      _entries.TryGetValue(file, out ZipArchiveEntry? entry)
          ? entry
          : throw new FileNotFoundException($"Archive has no file '{file}'.");

  private Stream OpenEntry(ZipArchiveEntry entry) {
    if (!_content.TryRetain()) {
      throw new ObjectDisposedException(nameof(ZipArchiveReader));
    }

    try {
      lock (_content.Gate) {
        return new EntryStream(_content, entry.Open(), _label);
      }
    }
    catch (Exception ex) {
      _content.Dispose();
      if (ex is InvalidDataException) {
        throw Invalid(_label, ex);
      }

      throw;
    }
  }

  /// The files of one ZipArchive share its stream, so they are read one at a time.
  private sealed class EntryStream(SharedContent shared, Stream inner, string label)
      : ReadOnlyStream {
    private bool _disposed;

    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();

    public override long Position {
      get => throw new NotSupportedException();
      set => throw new NotSupportedException();
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override int Read(Span<byte> buffer) {
      lock (shared.Gate) {
        ObjectDisposedException.ThrowIf(_disposed, this);
        try {
          return inner.Read(buffer);
        }
        catch (InvalidDataException ex) {
          throw Invalid(label, ex);
        }
      }
    }

    protected override void Dispose(bool disposing) {
      if (disposing && !_disposed) {
        _disposed = true;
        lock (shared.Gate) {
          inner.Dispose();
        }

        shared.Dispose();
      }

      base.Dispose(disposing);
    }
  }
}

/// Directory IStreamArchiveReader backed by IFileSystem.
internal sealed class DirectoryArchiveReader : IStreamArchiveReader {
  private readonly IFileSystem _fs;
  private readonly string _root;
  private readonly IReadOnlyList<string> _files;

  /// With topLevelOnly, only the files at the root of the directory.
  public DirectoryArchiveReader(IFileSystem fs, string root, bool topLevelOnly = false) {
    _fs = fs;
    _root = fs.Path.TrimEndingDirectorySeparator(fs.Path.GetFullPath(root));
    _files = [
      .. fs.Directory.EnumerateFiles(
              _root, "*", topLevelOnly ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories)
          .Select(f => fs.Path.GetRelativePath(_root, f).Replace('\\', '/'))
          .Order(StringComparer.Ordinal),
    ];
  }

  public IReadOnlyList<string> Files() => _files;

  public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    return _fs.File.ReadAllBytesAsync(Full(file), cancellationToken);
  }

  public Task<Stream> OpenStreamAsync(string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    return Task.FromResult<Stream>(_fs.File.OpenRead(Full(file)));
  }

  public void Dispose() { }

  private string Full(string file) => _fs.Path.Combine([_root, .. file.Split('/')]);
}

/// An archive of one file, whose content is produced when it is first read and kept until the
/// archive is disposed.
internal sealed class SingleFileArchiveReader(
    string fileName, Func<CancellationToken, Task<SharedContent>> produce) : IStreamArchiveReader {
  private readonly IReadOnlyList<string> _files = [fileName];
  private readonly SemaphoreSlim _producing = new(1, 1);
  private readonly Lock _gate = new();
  private SharedContent? _content;
  private bool _disposed;

  /// An archive whose file has the content given.
  public SingleFileArchiveReader(string fileName, SharedContent content)
      : this(fileName, _ => Task.FromResult(content)) {
    _content = content;
  }

  public IReadOnlyList<string> Files() => _files;

  public async Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
    await using Stream stream = await OpenStreamAsync(file, cancellationToken);
    return await ArchiveStreams.ReadAllAsync(stream, -1, cancellationToken);
  }

  public async Task<Stream> OpenStreamAsync(
      string file, CancellationToken cancellationToken = default) {
    cancellationToken.ThrowIfCancellationRequested();
    if (!string.Equals(file, fileName, StringComparison.Ordinal)) {
      throw new FileNotFoundException($"Archive has no file '{file}'.");
    }

    await _producing.WaitAsync(cancellationToken);
    try {
      lock (_gate) {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_content is not null) {
          return _content.View();
        }
      }

      SharedContent content = await produce(cancellationToken);
      lock (_gate) {
        if (!_disposed) {
          _content = content;
          return content.View();
        }
      }

      content.Dispose();
      throw new ObjectDisposedException(nameof(SingleFileArchiveReader));
    }
    finally {
      _producing.Release();
    }
  }

  public void Dispose() {
    lock (_gate) {
      _disposed = true;
      _content?.Dispose();
      _content = null;
    }
  }
}
