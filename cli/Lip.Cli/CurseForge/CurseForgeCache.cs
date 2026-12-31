using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace Lip.Cli.Modules.CurseForge;

/// What the process read of CurseForge projects lately, by transport, API key and project.
/// Callers asking for a project while it is read share that read, which stops only when every
/// one of them has cancelled. Failures are not kept.
internal sealed class CurseForgeCache<T>(TimeSpan lifetime, int capacity) where T : class {
  private readonly ConditionalWeakTable<HttpMessageHandler, Dictionary<(string, string), Entry>>
      _tables = [];

  private readonly TimeSpan _lifetime = lifetime;
  private readonly int _capacity = capacity;

  public async Task<T> GetAsync(
      HttpMessageHandler transport,
      string apiKey,
      string project,
      Func<CancellationToken, Task<T>> load,
      CancellationToken ct) {
    ct.ThrowIfCancellationRequested();
    Dictionary<(string, string), Entry> entries = _tables.GetValue(transport, _ => []);
    (string, string) key =
        (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey))), project);

    Entry? entry;
    bool start = false;
    lock (entries) {
      if (entries.TryGetValue(key, out entry) && entry.Value is { } kept) {
        if (Stopwatch.GetElapsedTime(entry.Loaded) < _lifetime) {
          return kept;
        }

        entries.Remove(key);
        entry = null;
      }

      if (entry is null) {
        entries[key] = entry = new Entry();
        start = true;
      }

      entry.Waiters++;
    }

    if (start) {
      Entry started = entry;
      _ = Task.Run(() => Run(entries, key, started, load), CancellationToken.None);
    }

    try {
      return await entry.Result.Task.WaitAsync(ct);
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) {
      bool abandon;
      lock (entries) {
        abandon = --entry.Waiters == 0 && entry.Value is null;
        if (abandon) {
          Forget(entries, key, entry);
        }
      }

      if (abandon) {
        await entry.Stop.CancelAsync();
      }

      throw;
    }
  }

  private async Task Run(
      Dictionary<(string, string), Entry> entries,
      (string, string) key,
      Entry entry,
      Func<CancellationToken, Task<T>> load) {
    try {
      T value = await load(entry.Stop.Token);
      lock (entries) {
        entry.Value = value;
        entry.Loaded = Stopwatch.GetTimestamp();
        Trim(entries);
      }

      entry.Result.SetResult(value);
    }
    catch (Exception ex) {
      lock (entries) {
        Forget(entries, key, entry);
      }

      entry.Result.SetException(ex);
      _ = entry.Result.Task.Exception;
    }
  }

  private void Trim(Dictionary<(string, string), Entry> entries) {
    if (entries.Count <= _capacity) {
      return;
    }

    List<KeyValuePair<(string, string), Entry>> loaded = [
      .. entries.Where(e => e.Value.Value is not null).OrderBy(e => e.Value.Loaded),
    ];
    int excess = entries.Count - _capacity;
    foreach (((string, string) key, Entry entry) in loaded) {
      if (excess-- > 0 || Stopwatch.GetElapsedTime(entry.Loaded) >= _lifetime) {
        entries.Remove(key);
      }
    }
  }

  private static void Forget(
      Dictionary<(string, string), Entry> entries, (string, string) key, Entry entry) {
    if (entries.TryGetValue(key, out Entry? current) && ReferenceEquals(current, entry)) {
      entries.Remove(key);
    }
  }

  private sealed class Entry {
    public TaskCompletionSource<T> Result { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public CancellationTokenSource Stop { get; } = new();

    public int Waiters { get; set; }

    public T? Value { get; set; }

    public long Loaded { get; set; }
  }
}
