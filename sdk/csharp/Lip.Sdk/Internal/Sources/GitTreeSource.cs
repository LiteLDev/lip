using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Flurl;
using Lip.Sdk.Internal.Git;
using Lip.Sdk.Internal.Infrastructure;

namespace Lip.Sdk.Internal.Sources;

/// A source backed by the tree of a remote git commit. The tree is listed lazily (once per
/// instance) without downloading any blob, and only the blobs of the keys read are downloaded,
/// never through the cache: OpenRead fetches its blob on every call unless Prefetch has
/// downloaded it into this instance's memory. Blob content is verified against its object id.
///
/// Keys are '/'-separated paths relative to the root tree. Only regular files (modes
/// 100644/100755) are exposed, as in a git archive (protocol/lip-package.7.scd, "Terms").
internal class GitTreeSource(IGitRemoteClient gitRemoteClient, Url repoUrl, string commitish) : ISource {
  private readonly IGitRemoteClient _gitRemoteClient = gitRemoteClient;
  private readonly Url _repoUrl = repoUrl;
  private readonly string _commitish = commitish;

  private readonly Lock _entriesLock = new();
  private Task<IReadOnlyDictionary<string, string>>? _entries;

  // Blobs downloaded by Prefetch, by object id.
  private readonly ConcurrentDictionary<string, Blob> _prefetched = new();

  // One prefetch at a time, so that one started ahead and the one that needs it share a fetch.
  private readonly SemaphoreSlim _prefetching = new(1);

  /// The cache of immutable objects that the client of this source shares, with the key of this
  /// commit in it; null when the client is not one of the network.
  internal (GitObjectCache Cache, string Key)? Immutable =>
      _gitRemoteClient is GitRemoteClient client && GitObject.IsObjectId(_commitish)
          ? (client.Objects, $"{GitRemoteClient.GetRepoKey(_repoUrl)}@{_commitish.ToLowerInvariant()}")
          : null;

  // Blocks on the first access unless the tree was listed already, e.g. via Create().
  public IEnumerable<string> Keys => Task.Run(GetEntries).GetAwaiter().GetResult().Keys;

  /// Creates a source and lists its tree up front, so later Keys accesses do not block.
  public static async Task<GitTreeSource> Create(
      IGitRemoteClient gitRemoteClient,
      Url repoUrl,
      string commitish) {
    GitTreeSource source = new(gitRemoteClient, repoUrl, commitish);

    await source.GetEntries();

    return source;
  }

  public async Task<Stream> OpenRead(string key) {
    string objectId = await GetObjectId(key);

    // A source that a plan hands over outlives the files of that plan.
    if (_prefetched.TryGetValue(objectId, out Blob? prefetched) && !prefetched.Released) {
      return Mcmod.ZipSource.OpenBlob(prefetched);
    }

    Dictionary<string, Blob> blobs = await FetchBlobs([objectId], keep: false);
    return Mcmod.ZipSource.OpenBlob(blobs[objectId]);
  }

  /// Downloads all blobs of the given keys that are not downloaded yet with a single request.
  public async Task Prefetch(IEnumerable<string> keys) {
    IReadOnlyDictionary<string, string> entries = await GetEntries();

    string[] wanted = [.. keys
        .Select(k => entries.TryGetValue(k, out string? oid)
            ? oid
            : throw new ArgumentException(NotInCommit(k)))];
    await _prefetching.WaitAsync(OperationScope.Token);
    try {
      HashSet<string> objectIds = [.. wanted.Where(
          oid => !_prefetched.TryGetValue(oid, out Blob? held) || held.Released)];
      if (objectIds.Count == 0) {
        return;
      }

      RunTrace.Write("git", $"Prefetch {objectIds.Count} files of commit {_commitish} in {_repoUrl}");
      foreach ((string objectId, Blob content) in await FetchBlobs(objectIds, keep: true)) {
        _prefetched[objectId] = content;
      }
    }
    finally {
      _prefetching.Release();
    }
  }

  // Fetches the given blobs with a single request and verifies each against its object id.
  private async Task<Dictionary<string, Blob>> FetchBlobs(
      IReadOnlyCollection<string> objectIds, bool keep) {
    IReadOnlyDictionary<string, string> entries = await GetEntries();
    List<(string Id, byte[] Content)> received = [];
    HashSet<string> seen = [];

    await _gitRemoteClient.FetchBlobs(_repoUrl, objectIds, async (oid, stream) => {
      if (!objectIds.Contains(oid) || !seen.Add(oid)) {
        await stream.CopyToAsync(Stream.Null);
        return;
      }

      using MemoryStream memory = new();
      await stream.CopyToAsync(memory);
      received.Add((oid, memory.ToArray()));
    });

    // The contents are checked side by side; the first damaged one received is reported.
    if (received.Count > 8) {
      Exception?[] failures = new Exception?[received.Count];
      Parallel.For(0, received.Count, i => {
        try {
          VerifyBlob(received[i].Id, received[i].Content, entries);
        }
        catch (InvalidDataException ex) {
          failures[i] = ex;
        }
      });
      if (failures.FirstOrDefault(e => e is not null) is { } failure) {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
      }
    } else {
      foreach ((string id, byte[] content) in received) {
        VerifyBlob(id, content, entries);
      }
    }

    string[] missing = [.. objectIds.Where(oid => !seen.Contains(oid))];
    if (missing.Length > 0) {
      throw new InvalidOperationException(
          $"The git server did not send {missing.Length} of the files lip asked for from commit"
          + $" {_commitish} in {_repoUrl}: {string.Join(", ", PathsOf(missing, entries))}. Try"
          + " again later.");
    }

    Dictionary<string, Blob> blobs = [];
    OperationScope? scope = keep ? OperationScope.Current : null;
    for (int i = 0; i < received.Count; i++) {
      (string id, byte[] content) = received[i];
      if (scope?.Store is { } store
          && (content.Length >= store.LargeFrom
          || (!scope.Reserve(content.Length) && content.Length >= store.SpillFrom))) {
        (string, Stream) temporary = store.CreateTemporary();
        try {
          await temporary.Item2.WriteAsync(content);
          blobs[id] = store.Seal(temporary);
        }
        catch {
          store.Discard(temporary);
          throw;
        }
      } else {
        blobs[id] = new MemoryBlob(content);
      }

      received[i] = default;
    }

    return blobs;
  }

  private async Task<string> GetObjectId(string key) {
    IReadOnlyDictionary<string, string> entries = await GetEntries();

    return entries.TryGetValue(key, out string? objectId)
        ? objectId
        : throw new ArgumentException(NotInCommit(key));
  }

  private string NotInCommit(string key) =>
      $"There is no file '{key}' in commit {_commitish} of {_repoUrl}.";

  // The paths of the given blobs, or the object ids of blobs not in the tree.
  private static IEnumerable<string> PathsOf(
      IEnumerable<string> objectIds,
      IReadOnlyDictionary<string, string> entries) {
    return objectIds.Select(oid => entries
        .Where(e => string.Equals(e.Value, oid, StringComparison.OrdinalIgnoreCase))
        .Select(e => $"'{e.Key}'")
        .FirstOrDefault() ?? oid);
  }

  // ListTree is called at most once per instance unless it fails, in which case the next access
  // retries.
  private Task<IReadOnlyDictionary<string, string>> GetEntries() {
    lock (_entriesLock) {
      if (_entries is null || _entries.IsFaulted || _entries.IsCanceled) {
        _entries = ListEntries();
      }

      return _entries;
    }
  }

  private async Task<IReadOnlyDictionary<string, string>> ListEntries() {
    IReadOnlyList<GitTreeEntry> tree = await _gitRemoteClient.ListTree(_repoUrl, _commitish);

    Dictionary<string, string> entries = tree.Where(e => e.IsRegularFile).ToDictionary(e => e.Path, e => e.ObjectId);
    if (entries.Count < tree.Count) {
      RunTrace.Write("git", $"Skip {tree.Count - entries.Count} symlinks and other non-regular files"
          + $" of commit {_commitish} in {_repoUrl}");
    }
    return entries;
  }

  // Checks that the git object hash of the blob ("blob <size>\0" + content) matches its SHA-1
  // object id.
  private void VerifyBlob(string objectId, byte[] content, IReadOnlyDictionary<string, string> entries) {
    using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
    hash.AppendData(Encoding.ASCII.GetBytes($"blob {content.Length}\0"));
    hash.AppendData(content);

    string actual = Convert.ToHexStringLower(hash.GetHashAndReset());
    if (!string.Equals(actual, objectId, StringComparison.OrdinalIgnoreCase)) {
      throw new InvalidDataException(
          $"The content of {PathsOf([objectId], entries).First()} downloaded from commit"
          + $" {_commitish} in {_repoUrl} is corrupt: its git object id is {actual}, but it should"
          + $" be {objectId}. The data was damaged on the way. Try again; if you use a GitHub"
          + " proxy, try without it.");
    }
  }
}
