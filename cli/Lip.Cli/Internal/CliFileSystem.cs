using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.Runtime.CompilerServices;
using Lip.Sdk.Host;

namespace Lip.Cli.Internal;

/// Test-only filesystem hook for CLI app-side modules (Catalog, ModConfig, Modpack) so CLI tests
/// using MockFileSystem can bind IFileSystem instances per IEnvironment or path.
internal static class CliFileSystem {
  private static readonly IFileSystem s_real = new FileSystem();
  private static readonly AsyncLocal<IFileSystem?> s_current = new();
  private static readonly ConditionalWeakTable<IEnvironment, IFileSystem> s_env = [];
  private static readonly ConcurrentDictionary<string, IFileSystem> s_paths =
      new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

  public static IFileSystem For(IEnvironment environment) =>
      s_env.TryGetValue(environment, out IFileSystem? fs) ? fs : s_current.Value ?? s_real;

  public static IFileSystem ForPath(string path) {
    if (!s_paths.IsEmpty && !string.IsNullOrEmpty(path)) {
      StringComparison cmp = OperatingSystem.IsWindows()
          ? StringComparison.OrdinalIgnoreCase
          : StringComparison.Ordinal;
      string normalized = Normalize(path);
      IFileSystem? best = null;
      int bestLen = -1;
      foreach ((string root, IFileSystem fs) in s_paths) {
        if (root.Length > bestLen && IsSameOrSubpath(normalized, root, cmp)) {
          best = fs;
          bestLen = root.Length;
        }
      }

      if (best is not null) {
        return best;
      }
    }

    return s_current.Value ?? s_real;
  }

  internal static void Bind(IEnvironment environment, IFileSystem fs) =>
      s_env.AddOrUpdate(environment, fs);

  internal static void BindPath(string root, IFileSystem fs) =>
      s_paths[Normalize(root)] = fs;

  internal static void UnbindPath(string root) =>
      s_paths.TryRemove(Normalize(root), out _);

  internal static IDisposable Use(IFileSystem fs) {
    IFileSystem? prev = s_current.Value;
    s_current.Value = fs;
    return new Scope(prev);
  }

  private static string Normalize(string path) =>
      path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

  private static bool IsSameOrSubpath(string candidate, string root, StringComparison cmp) =>
      string.Equals(candidate, root, cmp)
      || (candidate.Length > root.Length
          && candidate.StartsWith(root, cmp)
          && (candidate[root.Length] == Path.DirectorySeparatorChar
              || candidate[root.Length] == Path.AltDirectorySeparatorChar));

  private sealed class Scope(IFileSystem? prev) : IDisposable {
    public void Dispose() => s_current.Value = prev;
  }
}
