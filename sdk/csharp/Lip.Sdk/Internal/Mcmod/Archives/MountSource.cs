using Lip.Sdk.Internal.Sources;

namespace Lip.Sdk.Internal.Mcmod;

/// Several sources as one: the files of each source are under its mount, a distinct directory
/// name without '/'. Used for the assets of an entry (protocol/lip-workspace.7.scd, "Installing and
/// uninstalling" step 2).
internal class MountSource(IReadOnlyList<(string Mount, ISource Source)> mounts) : ISource {
  private readonly IReadOnlyList<(string Mount, ISource Source)> _mounts = mounts;

  /// Keys in mount order, each source's keys in its own order.
  public IEnumerable<string> Keys => _mounts.SelectMany(m => m.Source.Keys.Select(k => $"{m.Mount}/{k}"));

  public Task<Stream> OpenRead(string key) {
    (ISource source, string innerKey) = Resolve(key);
    return source.OpenRead(innerKey);
  }

  public async Task Prefetch(IEnumerable<string> keys) {
    List<IGrouping<ISource, string>> groups = [.. keys.Select(Resolve)
        .GroupBy(r => r.Source, r => r.Key)];
    if (groups.Count > 1 && groups.All(g => g.Key is ZipSource or GitTreeSource)) {
      Task[] fetching = [.. groups.Select(g => g.Key.Prefetch(g))];
      try {
        await Task.WhenAll(fetching);
      }
      catch (Exception) {
        // The failure of the first asset, as when they are fetched one after another.
        foreach (Task task in fetching) {
          await task;
        }
      }

      return;
    }

    foreach (IGrouping<ISource, string> group in groups) {
      await group.Key.Prefetch(group);
    }
  }

  /// The source that holds a key and the key in it; nulls when none does.
  internal (ISource? Source, string Key) Inner(string key) {
    int slash = key.IndexOf('/');
    ISource? source = slash < 0 ? null : _mounts.FirstOrDefault(m => m.Mount == key[..slash]).Source;
    return source is null ? (null, key) : (source, key[(slash + 1)..]);
  }

  private (ISource Source, string Key) Resolve(string key) {
    int slash = key.IndexOf('/');
    ISource? source = slash < 0 ? null : _mounts.FirstOrDefault(m => m.Mount == key[..slash]).Source;
    return source is null
        ? throw new ArgumentException($"No asset of the package has the file '{key}'.")
        : (source, key[(slash + 1)..]);
  }
}
