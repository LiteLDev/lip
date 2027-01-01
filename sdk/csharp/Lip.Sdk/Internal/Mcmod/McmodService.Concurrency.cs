using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod.Install;
using Lip.Sdk.Internal.Mcmod.Resolution;
using Lip.Sdk.Internal.Sources;
using Lip.Sdk.Internal.Storage;

namespace Lip.Sdk.Internal.Mcmod;

/// Concurrent operations on one workspace (protocol/lip-sdk.3.scd, "Concurrent operations") and
/// the work that one operation does side by side.
internal partial class McmodService {
  /// How many assets one operation fetches at once.
  private const int MaxAssetFetches = 6;

  /// How many assets the operations of the process fetch ahead at once.
  private static readonly SemaphoreSlim s_assetFetches = new(16);

  /// Whether the operation is preparing: resolving and fetching before it takes the lock.
  private bool _preparing;

  private ResolverCache? _memo;

  private bool ReadsAhead => _archiveProvider is ArchiveProvider { ReadsAhead: true };

  /// Runs an operation that may prepare: with HostProfile.Concurrent, once without the lock
  /// to resolve and fetch, then under the lock, reusing what that read.
  private async Task<OperationResult> Prepared(
      McmodOperationOptions options, Func<Task<OperationResult>> operation) {
    if (!_profile.Concurrent || options.DryRun) {
      return await operation();
    }

    options.CancellationToken.ThrowIfCancellationRequested();
    string root = _fs.Path.GetFullPath(_workspaceRoot());
    if (_fs.File.Exists(JournalPath(root)) && !WorkspaceCoordinator.IsHeld(_fs, root)) {
      RunTrace.Write("workspace", "Not preparing: an interrupted operation left its journal");
      return await operation();
    }

    _memo = _resolverCache ?? new ResolverCache();
    _memo.Local = new ResolverCache();
    if (_archiveProvider is ArchiveProvider provider) {
      provider.Memoize = true;
    }

    _preparing = true;
    try {
      RunTrace.Write("workspace", $"Preparing an operation on {root}");
      await operation();
    }
    catch (Exception ex) when (!options.CancellationToken.IsCancellationRequested) {
      RunTrace.Write("workspace", $"Preparing failed, which the operation decides under the lock:"
          + $" {ex.GetType().Name}: {ex.Message}");
    }
    finally {
      _preparing = false;
      _unreadOrigins.Clear();
      if (OperationScope.Current is { } scope) {
        await scope.StopBackground();
      }
    }

    options.CancellationToken.ThrowIfCancellationRequested();
    return await operation();
  }

  private Task<WorkspaceMutex> TakeLock(string root, McmodOperationOptions options) {
    string path = _lockStore.GetMutexPath(root);
    return _profile.Concurrent
        ? WorkspaceCoordinator.Acquire(_fs, path, root, options.CancellationToken)
        : Task.FromResult(WorkspaceCoordinator.Track(
            _fs, root, WorkspaceMutex.Acquire(_fs, path, root)));
  }

  /// Starts resolving several requests side by side; the caller still asks for each in order.
  private IDisposable? ReadAhead(
      Workspace workspace, IEnumerable<PackageRequest> requests, int least = 2) {
    if (!ReadsAhead) {
      return null;
    }

    List<PackageRequest> ahead = [.. requests.Where(r => r.Local is null)];
    if (ahead.Count < least) {
      return null;
    }

    IDisposable scope = workspace.Resolver.BeginSpeculation();
    foreach (PackageRequest request in ahead) {
      workspace.Resolver.PrefetchRequest(request.Ref, request.Range, workspace.Environment);
    }

    return scope;
  }

  /// What fetching the assets of the packages to install takes, in installation order.
  private static List<Func<Task>> Fetches(ChangeSet changeSet, bool files) {
    List<Func<Task>> fetches = [];
    foreach (InstallChange change in changeSet.Changes.OfType<InstallChange>()) {
      Candidate candidate = change.Candidate;
      IReadOnlyList<EntryAsset> assets = candidate.Package.Entry.Assets;
      for (int i = 0; i < candidate.Assets.Count; i++) {
        AssetHandle asset = candidate.Assets[i];
        EntryAsset? entry = i < assets.Count ? assets[i] : null;
        if (asset.Downloaded) {
          fetches.Add(async () => {
            ISource source = await asset.Open();
            if (files && entry is not null) {
              await FetchFiles(entry, source);
            }
          });
        } else if (files && entry is not null && MayBeGit(candidate)) {
          fetches.Add(async () => {
            ISource source = candidate.Archive.Source is DeferredSource deferred
                ? await deferred.Opened()
                : candidate.Archive.Source;
            if (source is not GitTreeSource) {
              return;
            }

            if (entry.Src is { } src) {
              await source.Prefetch([src]);
            } else {
              await FetchFiles(entry, source);
            }
          });
        }
      }
    }

    return fetches;
  }

  private static bool MayBeGit(Candidate candidate) =>
      candidate.Archive.Commit is not null
      && candidate.Archive.Source is GitTreeSource or DeferredSource;

  private static async Task FetchFiles(EntryAsset entry, ISource source) {
    if (source is GitTreeSource or ZipSource
        && McmodInstaller.LikelyKeys(entry, source) is { Count: > 0 } keys) {
      await source.Prefetch(keys);
    }
  }

  /// Runs fetches, a few at a time. Failures are left for planning to report, in order.
  private static async Task FetchAll(
      List<Func<Task>> fetches, CancellationToken stop, bool shared = true) {
    OperationScope.UseToken(stop);
    using SemaphoreSlim slots = new(MaxAssetFetches);
    List<Task> running = [];
    foreach (Func<Task> fetch in fetches) {
      try {
        await slots.WaitAsync(stop);
      }
      catch (OperationCanceledException) {
        break;
      }

      running.Add(Task.Run(async () => {
        try {
          if (!shared) {
            await fetch();
            return;
          }

          await s_assetFetches.WaitAsync(stop);
          try {
            await fetch();
          }
          finally {
            s_assetFetches.Release();
          }
        }
        catch (Exception ex) {
          RunTrace.Write("download", $"Obtaining an asset ahead failed: {ex.GetType().Name}:"
              + $" {ex.Message}");
        }
        finally {
          slots.Release();
        }
      }, CancellationToken.None));
    }

    await Task.WhenAll(running);
  }

  /// Starts to obtain the assets of the packages that the changes install, in order, a few at a
  /// time, while the packages are planned one after another. A failure is left for planning to
  /// report, in order.
  private Task PrefetchAssets(ChangeSet changeSet, bool dryRun, CancellationToken stop) {
    List<Func<Task>> fetches = Fetches(changeSet, files: !dryRun && ReadsAhead);
    if (fetches.Count < 2) {
      return Task.CompletedTask;
    }

    bool shared = ReadsAhead;
    Task fetching = Task.Run(() => FetchAll(fetches, stop, shared), CancellationToken.None);
    // Only fetches that stop when cancelled are waited for.
    return shared ? fetching : Task.CompletedTask;
  }

  /// The end of preparing: fetches what the changes need.
  private static async Task<OperationResult> FetchPrepared(
      ChangeSet changeSet, CancellationToken cancellationToken) {
    await FetchAll(Fetches(changeSet, files: true), cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();
    return OperationResult.Unchanged;
  }

  /// Shows the messages of an operation, but not those of preparing it, which the operation
  /// repeats under the lock; progress shows either way.
  private sealed class PreparingInteraction(IUserInteraction inner, Func<bool> preparing)
      : IUserInteraction {
    public Task PrintInfo(string message) =>
        preparing() ? Task.CompletedTask : inner.PrintInfo(message);

    public Task PrintSuccess(string message) =>
        preparing() ? Task.CompletedTask : inner.PrintSuccess(message);

    public Task PrintWarning(string message) =>
        preparing() ? Task.CompletedTask : inner.PrintWarning(message);

    public Task PrintError(string message) =>
        preparing() ? Task.CompletedTask : inner.PrintError(message);

    public Task RunWithProgress(string message, Func<IProgress<double>, Task> action) =>
        inner.RunWithProgress(message, action);

    public Task ReportProgress(Progress progress, string message) =>
        inner.ReportProgress(progress, message);

    public Task<string> Ask(string question) => preparing()
        ? throw new CannotAskException($"Needs {question} before the workspace lock is held.")
        : inner.Ask(question);
  }
}
