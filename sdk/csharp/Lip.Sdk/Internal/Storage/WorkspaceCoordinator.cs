using System.IO.Abstractions;
using System.Runtime.CompilerServices;
using Lip.Sdk.Internal.Infrastructure;

namespace Lip.Sdk.Internal.Storage;

/// Hands the lock of each workspace to the operations of this process that wait for it
/// (protocol/lip-sdk.3.scd, "Concurrent operations"), in the order in which they began to wait.
/// While another process holds the lock file, the first of them tries again, less and less often.
internal static class WorkspaceCoordinator {
  private static readonly TimeSpan s_firstPause = TimeSpan.FromMilliseconds(10);
  private static readonly TimeSpan s_longestPause = TimeSpan.FromMilliseconds(250);

  private static readonly Lock s_gate = new();
  private static readonly Dictionary<string, Queue> s_real = new(
      OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
          ? StringComparer.OrdinalIgnoreCase
          : StringComparer.Ordinal);
  private static readonly ConditionalWeakTable<IFileSystem, Dictionary<string, Queue>> s_others = [];

  /// Whether an operation of this process holds the lock of the workspace.
  public static bool IsHeld(IFileSystem fs, string root) {
    string key = Canonical(fs, root);
    lock (s_gate) {
      return Queues(fs).TryGetValue(key, out Queue? queue) && queue.Held;
    }
  }

  /// Notes that an operation that did not wait took the lock, so that others see it held.
  public static WorkspaceMutex Track(IFileSystem fs, string root, WorkspaceMutex mutex) {
    string key = Canonical(fs, root);
    lock (s_gate) {
      Dictionary<string, Queue> queues = Queues(fs);
      if (queues.ContainsKey(key)) {
        // Someone waits already: they find the lock free by trying again.
        return mutex;
      }

      Queue queue = new() { Held = true, Busy = true };
      queues[key] = queue;
      mutex.Released = () => Release(queues, key, queue);
    }

    return mutex;
  }

  /// Waits for the lock of the workspace and takes it.
  public static async Task<WorkspaceMutex> Acquire(
      IFileSystem fs, string path, string root, CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    string key = Canonical(fs, root);
    Dictionary<string, Queue> queues;
    Queue queue;
    TaskCompletionSource? turn = null;
    lock (s_gate) {
      queues = Queues(fs);
      if (!queues.TryGetValue(key, out Queue? found)) {
        found = new Queue();
        queues[key] = found;
      }

      queue = found;
      if (queue.Busy) {
        turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        queue.Waiting.AddLast(turn);
      } else {
        queue.Busy = true;
      }
    }

    if (turn is not null) {
      RunTrace.Write("lock", $"Waiting for the workspace lock {path}");
      try {
        await turn.Task.WaitAsync(cancellationToken);
      }
      catch (OperationCanceledException) {
        bool handed;
        lock (s_gate) {
          handed = !queue.Waiting.Remove(turn);
        }

        if (handed) {
          Release(queues, key, queue);
        }

        throw;
      }
    }

    try {
      TimeSpan pause = s_firstPause;
      while (true) {
        cancellationToken.ThrowIfCancellationRequested();
        try {
          WorkspaceMutex mutex = WorkspaceMutex.Acquire(fs, path, root);
          lock (s_gate) {
            queue.Held = true;
          }

          mutex.Released = () => Release(queues, key, queue);
          return mutex;
        }
        catch (WorkspaceBusyException) {
          await Task.Delay(pause, cancellationToken);
          pause = pause * 2 > s_longestPause ? s_longestPause : pause * 2;
        }
      }
    }
    catch {
      Release(queues, key, queue);
      throw;
    }
  }

  private static void Release(Dictionary<string, Queue> queues, string key, Queue queue) {
    lock (s_gate) {
      queue.Held = false;
      if (queue.Waiting.First is { } next) {
        queue.Waiting.RemoveFirst();
        next.Value.SetResult();
      } else {
        queue.Busy = false;
        queues.Remove(key);
      }
    }
  }

  private static Dictionary<string, Queue> Queues(IFileSystem fs) =>
      fs is FileSystem ? s_real : s_others.GetValue(fs, _ => new Dictionary<string, Queue>());

  /// The full path of a workspace with the links on its way resolved.
  internal static string Canonical(IFileSystem fs, string root) {
    string full = fs.Path.TrimEndingDirectorySeparator(fs.Path.GetFullPath(root));
    if (fs is not FileSystem) {
      return full;
    }

    try {
      return Resolve(full, 0);
    }
    catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
      return full;
    }
  }

  private static string Resolve(string path, int depth) {
    string? parent = Path.GetDirectoryName(path);
    if (parent is null || depth > 32) {
      return path;
    }

    string resolved = Path.Join(Resolve(parent, depth), Path.GetFileName(path));
    DirectoryInfo directory = new(resolved);
    return directory.LinkTarget is not null
        && directory.ResolveLinkTarget(returnFinalTarget: true) is { } target
        ? Resolve(Path.TrimEndingDirectorySeparator(Path.GetFullPath(target.FullName)), depth + 1)
        : resolved;
  }

  private sealed class Queue {
    public bool Busy { get; set; }

    public bool Held { get; set; }

    public LinkedList<TaskCompletionSource> Waiting { get; } = [];
  }
}
