using System.IO.Abstractions;
using System.Runtime.CompilerServices;
using Lip.Sdk.Host;
using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Infrastructure;

/// Internal test-only hooks allowing unit tests in Lip.Sdk.Tests and Lip.Cli.Tests to run
/// in-memory against MockFileSystem and fake IArchiveProvider without altering Lip.Sdk's
/// public API or exposing internals to Lip.Cli.
internal static class SdkTestHooks {
  private static readonly IFileSystem s_real = new FileSystem();
  private static readonly AsyncLocal<IFileSystem?> s_fileSystem = new();
  private static readonly AsyncLocal<IArchiveProvider?> s_archives = new();
  private static readonly ConditionalWeakTable<IEnvironment, IFileSystem> s_envFileSystems = [];
  private static readonly ConditionalWeakTable<IEnvironment, IArchiveProvider> s_envArchives = [];

  internal static IFileSystem CurrentFileSystem => s_fileSystem.Value ?? s_real;

  internal static IArchiveProvider? CurrentArchiveProvider => s_archives.Value;

  internal static IFileSystem FileSystemFor(IEnvironment environment) =>
      s_envFileSystems.TryGetValue(environment, out IFileSystem? fs) ? fs : CurrentFileSystem;

  internal static IArchiveProvider? ArchiveProviderFor(IEnvironment environment) =>
      s_envArchives.TryGetValue(environment, out IArchiveProvider? provider)
          ? provider
          : CurrentArchiveProvider;

  internal static void Bind(
      IEnvironment environment, IFileSystem fileSystem, IArchiveProvider? archiveProvider = null) {
    s_envFileSystems.AddOrUpdate(environment, fileSystem);
    if (archiveProvider is not null) {
      s_envArchives.AddOrUpdate(environment, archiveProvider);
    }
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
