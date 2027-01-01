using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.Runtime.CompilerServices;
using Lip.Sdk.Internal.Mcmod;

namespace Lip.Sdk.Internal.Infrastructure;

/// Internal test-only hooks allowing unit tests in Lip.Sdk.Tests and Lip.Cli.Tests to run
/// in-memory against MockFileSystem and fake IArchiveProvider without altering Lip.Sdk's
/// public API or exposing internals to Lip.Cli.
internal static class SdkTestHooks {
  private static readonly IFileSystem s_real = new FileSystem();
  private static readonly AsyncLocal<IFileSystem?> s_fileSystem = new();
  private static readonly AsyncLocal<IArchiveProvider?> s_archives = new();
  private static readonly ConditionalWeakTable<HostEnvironment, IFileSystem> s_envFileSystems = [];
  private static readonly ConditionalWeakTable<HostEnvironment, IArchiveProvider> s_envArchives = [];
  private static readonly ConcurrentDictionary<string, IFileSystem> s_pathFileSystems =
      new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

  internal static IFileSystem CurrentFileSystem => s_fileSystem.Value ?? s_real;

  internal static IArchiveProvider? CurrentArchiveProvider => s_archives.Value;

  internal static IFileSystem FileSystemFor(HostEnvironment environment) =>
      s_envFileSystems.TryGetValue(environment, out IFileSystem? fs) ? fs : CurrentFileSystem;

  internal static IFileSystem FileSystemForPath(string path) {
    if (!s_pathFileSystems.IsEmpty && !string.IsNullOrEmpty(path)) {
      StringComparison comparison = OperatingSystem.IsWindows()
          ? StringComparison.OrdinalIgnoreCase
          : StringComparison.Ordinal;
      string normalized = NormalizePath(path);
      IFileSystem? best = null;
      int bestLen = -1;
      foreach ((string root, IFileSystem fs) in s_pathFileSystems) {
        if (root.Length > bestLen && IsSameOrSubpath(normalized, root, comparison)) {
          best = fs;
          bestLen = root.Length;
        }
      }

      if (best is not null) {
        return best;
      }
    }

    return CurrentFileSystem;
  }

  internal static IArchiveProvider? ArchiveProviderFor(HostEnvironment environment) =>
      s_envArchives.TryGetValue(environment, out IArchiveProvider? provider)
          ? provider
          : CurrentArchiveProvider;

  internal static void Bind(
      HostEnvironment environment, IFileSystem fileSystem, IArchiveProvider? archiveProvider = null) {
    s_envFileSystems.AddOrUpdate(environment, fileSystem);
    if (archiveProvider is not null) {
      s_envArchives.AddOrUpdate(environment, archiveProvider);
    }
  }

  internal static void BindPath(string root, IFileSystem fileSystem) {
    s_pathFileSystems[NormalizePath(root)] = fileSystem;
  }

  internal static void UnbindPath(string root) {
    s_pathFileSystems.TryRemove(NormalizePath(root), out _);
  }

  private static string NormalizePath(string path) =>
      path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

  private static bool IsSameOrSubpath(string candidate, string root, StringComparison comparison) {
    if (string.Equals(candidate, root, comparison)) {
      return true;
    }

    return candidate.Length > root.Length
        && candidate.StartsWith(root, comparison)
        && (candidate[root.Length] == Path.DirectorySeparatorChar
            || candidate[root.Length] == Path.AltDirectorySeparatorChar);
  }

  internal static IDisposable Use(IFileSystem fileSystem, IArchiveProvider? archiveProvider = null) {
    IFileSystem? previousFs = s_fileSystem.Value;
    IArchiveProvider? previousArchives = s_archives.Value;
    s_fileSystem.Value = fileSystem;
    if (archiveProvider is not null) {
      s_archives.Value = archiveProvider;
    }

    return new Scope(previousFs, previousArchives, archiveProvider is not null);
  }

  private sealed class Scope(
      IFileSystem? previousFs, IArchiveProvider? previousArchives, bool restoreArchives)
      : IDisposable {
    public void Dispose() {
      s_fileSystem.Value = previousFs;
      if (restoreArchives) {
        s_archives.Value = previousArchives;
      }
    }
  }
}
