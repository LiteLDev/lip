using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Sources;

namespace Lip.Sdk.Internal.Mcmod;

/// The files of a ZIP file held in memory or, when large, in a file. Unlike ArchiveSource, which
/// detects the archive format, this reads the content strictly as ZIP with the same parser
/// ZipValidator checks it with, so the entries that were validated are exactly the entries that
/// are served.
///
/// description names the archive in error messages (e.g. "the download of <URL>");
/// cachedDownload says the content was read from a download in the lip cache, which
/// 'lip cache clean' removes.
internal class ZipSource : ISource {
  /// How many files are extracted at once.
  private const int MaxExtractions = 4;

  private readonly Blob _content;
  private readonly string _description;
  private readonly bool _cachedDownload;
  private readonly Lazy<Index> _index;
  private readonly Lazy<Dictionary<string, long>> _stored;

  // Files extracted by Prefetch, by key.
  private readonly ConcurrentDictionary<string, Blob> _prefetched = new();

  // Opened archives that no reader uses now.
  private readonly ConcurrentBag<ZipArchive> _idle = [];

  public ZipSource(byte[] content, string? description = null, bool cachedDownload = false)
      : this(new MemoryBlob(content), description, cachedDownload) {
  }

  public ZipSource(Blob content, string? description = null, bool cachedDownload = false) {
    _content = content;
    _description = description ?? "the ZIP archive";
    _cachedDownload = cachedDownload;
    _index = new(ReadIndex);
    _stored = new(FindStored);
  }

  public IEnumerable<string> Keys => _index.Value.Keys;

  public async Task<Stream> OpenRead(string key) {
    if (_prefetched.TryGetValue(key, out Blob? prefetched)) {
      return OpenBlob(prefetched);
    }

    using Reader reader = new(this);
    return OpenBlob(await Extract(reader, key, keep: false));
  }

  internal static Stream OpenBlob(Blob blob) =>
      blob is MemoryBlob memory ? new MemoryStream(memory.Bytes, writable: false) : blob.Open();

  /// The content of a file stored without compression, as a window on this archive; null when
  /// the file is compressed or cannot be located so.
  public Blob? StoredWindow(string key) {
    if (!_index.Value.Entries.TryGetValue(key, out Entry entry)
        || !_stored.Value.TryGetValue(key, out long offset)) {
      return null;
    }

    return new WindowBlob(_content, offset, entry.Length);
  }

  /// Extracts the given files now, so that a damaged file or one compressed with a method lip
  /// does not support fails here rather than when it is read. Files are extracted side by side;
  /// the failure reported is that of the first of keys that fails.
  public async Task Prefetch(IEnumerable<string> keys) {
    string[] missing = [.. keys.Where(k => !_prefetched.ContainsKey(k)).Distinct()];
    if (missing.Length == 0) {
      return;
    }

    int workers = missing.Length < 8 ? 1 : Math.Min(MaxExtractions, Environment.ProcessorCount);
    if (workers <= 1) {
      using Reader reader = new(this);
      foreach (string key in missing) {
        _prefetched.TryAdd(key, await Extract(reader, key, keep: true));
      }

      return;
    }

    _ = _index.Value;
    Exception?[] failures = new Exception?[missing.Length];
    int next = -1;
    int firstFailure = missing.Length;
    async Task Work() {
      using Reader reader = new(this);
      int i;
      while ((i = Interlocked.Increment(ref next)) < missing.Length
          && i < Volatile.Read(ref firstFailure)) {
        try {
          _prefetched.TryAdd(missing[i], await Extract(reader, missing[i], keep: true));
        }
        catch (Exception ex) {
          failures[i] = ex;
          int seen = Volatile.Read(ref firstFailure);
          while (i < seen) {
            int before = Interlocked.CompareExchange(ref firstFailure, i, seen);
            if (before == seen) {
              break;
            }

            seen = before;
          }
        }
      }
    }

    await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Task.Run(Work)));
    if (failures.FirstOrDefault(f => f is not null) is { } failure) {
      System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
    }
  }

  private async Task<Blob> Extract(Reader reader, string key, bool keep) {
    if (!_index.Value.Entries.TryGetValue(key, out Entry found)) {
      throw new ArgumentException($"{Capitalize(_description)} has no file '{key}'.");
    }

    if (BlobStore.Current is { } store && found.Length >= store.LargeFrom
        && StoredWindow(key) is { } window) {
      return window;
    }

    ZipArchiveEntry entry = reader.Zip.Entries[found.Position];
    try {
      using Stream entryStream = entry.Open();
      return await BlobStore.CopyAsync(
          entryStream, found.Length, budget: keep, OperationScope.Token);
    }
    catch (InvalidDataException ex) {
      throw new InvalidDataException(
          $"Could not extract '{key}' from {_description}: the archive is damaged, or the file is"
          + " compressed with a method lip does not support (only Deflate, Deflate64 and no"
          + " compression are supported)." + DamagedAdvice, ex);
    }
  }

  private Index ReadIndex() {
    using Reader reader = new(this);
    List<string> keys = [];
    Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
    for (int i = 0; i < reader.Zip.Entries.Count; i++) {
      ZipArchiveEntry entry = reader.Zip.Entries[i];
      if (!IsDirectory(entry) && entries.TryAdd(entry.FullName, new Entry(i, entry.Length))) {
        keys.Add(entry.FullName);
      }
    }

    return new Index(keys.AsReadOnly(), entries);
  }

  /// The offsets of the data of the entries stored without compression, read from the central
  /// directory. Empty for archives of a form this does not read (ZIP64, encrypted, prefixed).
  private Dictionary<string, long> FindStored() {
    Dictionary<string, long> stored = new(StringComparer.Ordinal);
    try {
      using Stream stream = _content.Open();
      int tailLength = (int)Math.Min(stream.Length, 22 + ushort.MaxValue);
      byte[] tail = new byte[tailLength];
      stream.Position = stream.Length - tailLength;
      stream.ReadExactly(tail);
      int end = tailLength - 22;
      while (end >= 0 && U32(tail, end) != 0x06054b50) {
        end--;
      }

      if (end < 0) {
        return stored;
      }

      int count = U16(tail, end + 10);
      long size = U32(tail, end + 12);
      long start = U32(tail, end + 16);
      long endOffset = stream.Length - tailLength + end;
      if (count == ushort.MaxValue || size > 16 << 20 || start + size != endOffset) {
        return stored;
      }

      byte[] directory = new byte[size];
      stream.Position = start;
      stream.ReadExactly(directory);
      HashSet<string> seen = new(StringComparer.Ordinal);
      byte[] local = new byte[30];
      int at = 0;
      for (int i = 0; i < count; i++) {
        if (at + 46 > directory.Length || U32(directory, at) != 0x02014b50) {
          return [];
        }

        int flags = U16(directory, at + 8);
        int method = U16(directory, at + 10);
        long compressed = U32(directory, at + 20);
        long length = U32(directory, at + 24);
        int nameLength = U16(directory, at + 28);
        int recordLength = 46 + nameLength + U16(directory, at + 30) + U16(directory, at + 32);
        long header = U32(directory, at + 42);
        if (at + recordLength > directory.Length) {
          return [];
        }

        string name = Encoding.UTF8.GetString(directory, at + 46, nameLength);
        if (seen.Add(name) && method == 0 && (flags & 0x41) == 0 && compressed == length
            && _index.Value.Entries.TryGetValue(name, out Entry entry) && entry.Length == length
            && header + 30 <= start) {
          stream.Position = header;
          stream.ReadExactly(local);
          long data = header + 30 + U16(local, 26) + U16(local, 28);
          if (U32(local, 0) == 0x04034b50 && U16(local, 8) == 0 && data + length <= start) {
            stored[name] = data;
          }
        }

        at += recordLength;
      }
    }
    catch (IOException) {
      return [];
    }

    return stored;
  }

  private static ushort U16(byte[] bytes, int at) =>
      BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at));

  private static uint U32(byte[] bytes, int at) =>
      BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at));

  /// Opens the archive, naming it in the errors of reading its directory.
  private ZipArchive OpenZip() {
    try {
      Stream stream = _content is MemoryBlob
          ? OpenBlob(_content)
          : new BufferedStream(_content.Open(), 16384);
      ZipArchive zip = new(stream, ZipArchiveMode.Read);
      _ = zip.Entries.Count;
      return zip;
    }
    catch (InvalidDataException ex) {
      throw new InvalidDataException(
          $"{Capitalize(_description)} is not a valid ZIP archive or is damaged." + DamagedAdvice,
          ex);
    }
  }

  private string DamagedAdvice => _cachedDownload
      ? " The cached download may be damaged: clear the cache and try again."
      : " Ask the package author to create the archive with a standard ZIP tool.";

  private static string Capitalize(string text) =>
      text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

  private static bool IsDirectory(ZipArchiveEntry entry) => entry.FullName.EndsWith('/');

  private readonly record struct Entry(int Position, long Length);

  private sealed record Index(IReadOnlyList<string> Keys, Dictionary<string, Entry> Entries);

  /// One reader's view of the archive: a ZipArchive serves one reader at a time.
  private sealed class Reader(ZipSource source) : IDisposable {
    public ZipArchive Zip { get; } =
        source._idle.TryTake(out ZipArchive? idle) ? idle : source.OpenZip();

    public void Dispose() {
      if (source._idle.Count < MaxExtractions) {
        source._idle.Add(Zip);
      } else {
        Zip.Dispose();
      }
    }
  }
}
