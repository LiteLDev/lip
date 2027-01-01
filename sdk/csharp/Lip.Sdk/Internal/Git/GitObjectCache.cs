namespace Lip.Sdk.Internal.Git;

/// What a git remote client read of immutable objects: the file lists of commits and the
/// contents of blobs, by repository and object id. An object id names its content, which the
/// client checks as it reads a pack, so what is kept here is what the remote would send again.
/// Bounded by an estimate of the memory it takes; the entries used least recently are dropped
/// first.
///
/// Shared keeps what the commands of this process read, so that the daemon, which carries out
/// the commands of many lip processes, reads each object once while it runs (until the entry is
/// dropped). The tags and branches of a repository are not objects and are not kept here: each
/// command reads them again.
internal sealed class GitObjectCache(long maxBytes = GitObjectCache.DefaultMaxBytes) {
  public const long DefaultMaxBytes = 64L * 1024 * 1024;

  /// Blobs larger than this are not kept, so that one large file does not push out everything
  /// else.
  public const int MaxBlobBytes = 4 * 1024 * 1024;

  public static GitObjectCache Shared { get; } = new();

  /// The trees that the clients sharing this cache are fetching.
  internal Infrastructure.SharedWorkTable<string, IReadOnlyList<GitTreeEntry>> TreesUnderWay {
    get;
  } = new(keep: false);

  /// The batches of blobs that the clients sharing this cache are fetching.
  internal Infrastructure.SharedWorkTable<string, IReadOnlyDictionary<string, byte[]>>
      BlobsUnderWay { get; } = new(keep: false);

  /// A value derived from immutable objects, such as the parsed package file of a commit.
  public bool TryGetDerived<T>(string key, out T value) where T : class {
    bool found = TryGet($"derived {key}", out object? kept) && kept is T;
    value = found ? (T)kept! : null!;
    return found;
  }

  public void AddDerived<T>(string key, T value, long size) where T : class =>
      Add($"derived {key}", value, size);

  private readonly long _maxBytes = maxBytes;
  private readonly Lock _gate = new();
  private readonly Dictionary<string, LinkedListNode<Entry>> _entries = [];
  private readonly LinkedList<Entry> _order = new();
  private long _bytes;

  public bool TryGetTree(string repoKey, string objectId, out IReadOnlyList<GitTreeEntry> tree) {
    bool found = TryGet($"tree {repoKey}@{objectId}", out object? value);
    tree = found ? (IReadOnlyList<GitTreeEntry>)value! : [];
    return found;
  }

  public void AddTree(string repoKey, string objectId, IReadOnlyList<GitTreeEntry> tree) {
    // Paths are UTF-16 strings; the rest is a rough estimate of the object overhead.
    long size = 64 + tree.Sum(e => 120L + (2L * e.Path.Length));
    Add($"tree {repoKey}@{objectId}", tree, size);
  }

  public bool TryGetBlob(string repoKey, string objectId, out byte[] content) {
    bool found = TryGet($"blob {repoKey}@{objectId}", out object? value);
    content = found ? (byte[])value! : [];
    return found;
  }

  public void AddBlob(string repoKey, string objectId, byte[] content) {
    if (content.Length <= MaxBlobBytes) {
      Add($"blob {repoKey}@{objectId}", content, 64 + content.Length);
    }
  }

  private bool TryGet(string key, out object? value) {
    lock (_gate) {
      if (_entries.TryGetValue(key, out LinkedListNode<Entry>? node)) {
        _order.Remove(node);
        _order.AddFirst(node);
        value = node.Value.Value;
        return true;
      }
    }
    value = null;
    return false;
  }

  private void Add(string key, object value, long size) {
    if (size > _maxBytes) {
      return;
    }

    lock (_gate) {
      if (_entries.ContainsKey(key)) {
        return;
      }

      _entries[key] = _order.AddFirst(new Entry(key, value, size));
      _bytes += size;
      while (_bytes > _maxBytes && _order.Last is { } last) {
        _order.RemoveLast();
        _entries.Remove(last.Value.Key);
        _bytes -= last.Value.Size;
      }
    }
  }

  private sealed record Entry(string Key, object Value, long Size);
}
