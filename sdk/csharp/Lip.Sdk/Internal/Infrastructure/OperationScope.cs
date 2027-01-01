using System.Collections.Concurrent;
using System.IO.Abstractions;

namespace Lip.Sdk.Internal.Infrastructure;

/// What the work of one operation shares along its asynchronous flow: the token
/// that cancels its network requests, the work it started in the background, which ends before
/// the operation returns, and the files it holds open, which are closed then.
internal sealed class OperationScope {
  private static readonly AsyncLocal<OperationScope?> s_current = new();
  private static readonly AsyncLocal<CancellationToken?> s_token = new();

  private CancellationTokenSource _background;
  private readonly ConcurrentDictionary<Task, byte> _tasks = new();
  private readonly List<IDisposable> _held = [];
  private bool _ended;
  private volatile bool _proxyDown;
  private long _extracted;

  public OperationScope(CancellationToken cancellationToken, BlobStore? store = null) {
    Cancellation = cancellationToken;
    Store = store;
    _background = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
  }

  /// The scope of the calling flow, or null outside an operation.
  public static OperationScope? Current => s_current.Value;

  /// The token that cancels the network requests of the calling flow.
  public static CancellationToken Token => s_token.Value ?? s_current.Value?.Cancellation ?? default;

  public CancellationToken Cancellation { get; }

  /// Where large content is kept for the operation; null when it stays in memory.
  public BlobStore? Store { get; }

  /// Whether a request of the operation through the GitHub proxy failed to connect or timed
  /// out, so that the later ones go directly (protocol/config.toml.5.scd).
  public bool ProxyDown {
    get => _proxyDown;
    set => _proxyDown = value;
  }

  /// Runs an operation of host in a scope of its own, with the failures of the SDK
  /// (protocol/lip-sdk.3.scd, "Errors" and "Cancellation").
  public static async Task<T> Run<T>(
      IFileSystem fs, Host host, Func<Task<T>> operation, CancellationToken cancellationToken) {
    HostContext.Use(host.Environment);
    OperationScope scope = new(cancellationToken, new BlobStore(fs, host.Environment.CacheDir));
    scope.Enter();
    try {
      return await operation();
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw Cancelled(ex);
    }
    catch (Exception ex) when (host.Profile.Concurrent && cancellationToken.IsCancellationRequested
        && ex is not LipException { Code: ErrorCodes.PkgTaskCancelled }) {
      // What a host or the network threw because the call was cancelled.
      throw Cancelled(ex);
    }
    catch (ArgumentException ex) {
      throw new LipException(ErrorCodes.PkgInvalidArgument, ex.Message, ex);
    }
    finally {
      await scope.End();
    }
  }

  private static LipException Cancelled(Exception ex) =>
      new(ErrorCodes.PkgTaskCancelled, "The operation was cancelled.", ex);

  /// Makes this the scope of the calling flow. Call it in the method that runs the operation.
  public void Enter() {
    s_current.Value = this;
    s_token.Value = null;
  }

  /// Makes token cancel the network requests of the rest of the calling flow.
  public static void UseToken(CancellationToken token) => s_token.Value = token;

  /// Takes bytes of the memory budget of the operation for extracted content; false when they
  /// do not fit.
  public bool Reserve(long bytes) {
    if (Interlocked.Add(ref _extracted, bytes) <= (Store?.MemoryBudget ?? long.MaxValue)) {
      return true;
    }

    Interlocked.Add(ref _extracted, -bytes);
    return false;
  }

  /// Closes resource when the operation ends; at once when it has ended.
  public T Hold<T>(T resource) where T : IDisposable {
    lock (_held) {
      if (!_ended) {
        _held.Add(resource);
        return resource;
      }
    }

    resource.Dispose();
    throw new OperationCanceledException("The operation has ended.");
  }

  /// Runs work in the background, with a token that is cancelled when the operation ends.
  /// Failures of work are traced only.
  public void Spawn(Func<CancellationToken, Task> work) {
    Task task;
    lock (_held) {
      if (_ended) {
        return;
      }

      CancellationToken token = _background.Token;
      task = Task.Run(async () => {
        UseToken(token);
        try {
          await work(token);
        }
        catch (Exception ex) {
          RunTrace.Write("prefetch", $"Background work stopped: {ex.GetType().Name}: {ex.Message}");
        }
      }, CancellationToken.None);
      _tasks[task] = 0;
    }

    _ = task.ContinueWith(
        t => _tasks.TryRemove(t, out _), CancellationToken.None,
        TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
  }

  /// Cancels the background work started so far and waits for it to end.
  public async Task StopBackground() {
    CancellationTokenSource stopped;
    Task[] tasks;
    lock (_held) {
      stopped = _background;
      tasks = [.. _tasks.Keys];
      _background = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
    }

    await stopped.CancelAsync();
    await Task.WhenAll(tasks);
    foreach (Task task in tasks) {
      _tasks.TryRemove(task, out _);
    }

    stopped.Dispose();
  }

  /// Stops the background work and closes what the operation holds.
  public async Task End() {
    List<IDisposable> held;
    lock (_held) {
      _ended = true;
      held = [.. _held];
      _held.Clear();
    }

    await StopBackground();
    foreach (IDisposable resource in held) {
      try {
        resource.Dispose();
      }
      catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
        RunTrace.Write("cache", $"Cannot release a file of the operation: {ex.Message}");
      }
    }

    _background.Dispose();
  }
}
