namespace Lip.Sdk.Internal.Infrastructure;

/// Work that several callers share: it runs once, with a token of its own, and is cancelled only
/// when every caller waiting for it has cancelled. A caller that cancels stops waiting at once
/// and leaves the work to the others.
internal sealed class SharedWork<T> {
  private readonly Lock _gate = new();
  private readonly CancellationTokenSource _cancel = new();
  private readonly Func<CancellationToken, Task<T>> _work;
  private readonly TaskCompletionSource<T> _done =
      new(TaskCreationOptions.RunContinuationsAsynchronously);
  private bool _started;
  private int _waiters;
  private bool _abandoned;

  public SharedWork(Func<CancellationToken, Task<T>> work) {
    _work = work;
  }

  private Task<T> Done => _done.Task;

  /// Whether the work completed successfully.
  public bool Succeeded {
    get {
      lock (_gate) {
        return Done.IsCompletedSuccessfully;
      }
    }
  }

  /// Whether no caller can use this work any more: it failed, or every waiter gave it up.
  public bool Dead {
    get {
      lock (_gate) {
        return _abandoned || Done.IsFaulted || Done.IsCanceled;
      }
    }
  }

  /// Joins the work, starting it when nobody has; null when it was abandoned before.
  public Task<T>? TryJoin(CancellationToken cancellationToken) {
    bool start = Reserve(cancellationToken, out bool joined);
    if (!joined) {
      return null;
    }

    return Join(start, cancellationToken);
  }

  /// Counts a waiter without starting the work; whether that waiter is to start it.
  internal bool Reserve(CancellationToken cancellationToken, out bool joined) {
    cancellationToken.ThrowIfCancellationRequested();
    lock (_gate) {
      joined = !_abandoned;
      if (!joined) {
        return false;
      }

      _waiters++;
      bool start = !_started;
      _started = true;
      return start;
    }
  }

  internal Task<T> Join(bool start, CancellationToken cancellationToken) {
    if (start) {
      _ = Start();
    }

    return Done.IsCompleted ? Done : Wait(Done, cancellationToken);
  }

  private async Task Start() {
    OperationScope.UseToken(_cancel.Token);
    try {
      _done.TrySetResult(await _work(_cancel.Token));
    }
    catch (OperationCanceledException ex) {
      _done.TrySetCanceled(ex.CancellationToken);
    }
    catch (Exception ex) {
      _done.TrySetException(ex);
      _ = _done.Task.Exception;
    }
  }

  private async Task<T> Wait(Task<T> task, CancellationToken cancellationToken) {
    try {
      return await task.WaitAsync(cancellationToken);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
      bool last;
      lock (_gate) {
        last = --_waiters == 0 && !task.IsCompleted;
        if (last) {
          _abandoned = true;
        }
      }

      if (last) {
        await _cancel.CancelAsync();
        // The last waiter sees the work end, so that nothing of it outlives its caller.
        try {
          await task;
        }
        catch (Exception ex) {
          RunTrace.Write("download", $"Gave up shared work: {ex.GetType().Name}: {ex.Message}");
        }
      }

      throw new OperationCanceledException(cancellationToken);
    }
  }
}

/// Shared work by key. With keep, successful results stay for later callers; otherwise only
/// work under way is shared.
internal sealed class SharedWorkTable<TKey, T>(bool keep, IEqualityComparer<TKey>? comparer = null)
    where TKey : notnull {
  private readonly Lock _gate = new();
  private readonly Dictionary<TKey, SharedWork<T>> _entries = new(comparer);

  public async Task<T> Run(
      TKey key, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) {
    while (true) {
      SharedWork<T>? entry;
      bool start;
      lock (_gate) {
        if (!_entries.TryGetValue(key, out entry) || entry.Dead) {
          entry = new SharedWork<T>(work);
          _entries[key] = entry;
        }

        start = entry.Reserve(cancellationToken, out bool joined);
        if (!joined) {
          continue;
        }
      }

      try {
        T result = await entry.Join(start, cancellationToken);
        if (!keep) {
          Remove(key, entry);
        }

        return result;
      }
      catch {
        if (entry.Dead) {
          Remove(key, entry);
        }

        throw;
      }
    }
  }

  /// A table holding the results that this one has now.
  public SharedWorkTable<TKey, T> CopyResults() {
    SharedWorkTable<TKey, T> copy = new(keep, comparer);
    lock (_gate) {
      foreach ((TKey key, SharedWork<T> entry) in _entries) {
        if (entry.Succeeded) {
          copy._entries[key] = entry;
        }
      }
    }

    return copy;
  }

  public void Forget(TKey key) {
    lock (_gate) {
      _entries.Remove(key);
    }
  }

  private void Remove(TKey key, SharedWork<T> entry) {
    lock (_gate) {
      if (_entries.TryGetValue(key, out SharedWork<T>? current) && current == entry) {
        _entries.Remove(key);
      }
    }
  }
}
