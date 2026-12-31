using System.IO.Abstractions;
using Lip.Cli.Host;
using Lip.Sdk.Tests.PackageFile;

namespace Lip.Cli.Tests.Host;

/// The server lock (protocol/lip-workspace.7.scd, "Server lock"), on the real file system, whose
/// sharing the lock is made of.
public sealed class ServerLockTests : IDisposable {
  private readonly FileSystem _fs = new();
  private readonly string _root =
      Directory.CreateTempSubdirectory("lip-server-lock-test-").FullName;

  public void Dispose() => Directory.Delete(_root, recursive: true);

  private ServerLock Acquire() {
    ServerLock.EnsureLipDirectory(_fs, _root);
    return ServerLock.Acquire(_fs, ServerLock.GetPath(_fs, _root), _root);
  }

  [Fact]
  public void IsHeld_WhileTheLockIsHeld_AndNotAfter() {
    ServerLock held = Acquire();

    Assert.True(ServerLock.IsHeld(_fs, _root));
    held.Dispose();
    Assert.False(ServerLock.IsHeld(_fs, _root));
  }

  [Fact]
  public void IsHeld_WorkspaceWithoutALockFile_IsFalseAndCreatesNothing() {
    Assert.False(ServerLock.IsHeld(_fs, _root));
    Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    Assert.False(ServerLock.IsHeld(_fs, Path.Join(_root, "missing")));
  }

  [Fact]
  public void IsHeld_TakesNoLock_SoTheLockCanBeTakenAfterIt() {
    Acquire().Dispose();

    Assert.False(ServerLock.IsHeld(_fs, _root));

    using ServerLock taken = Acquire();
    Assert.True(ServerLock.IsHeld(_fs, _root));
  }

  [Fact]
  public async Task Acquire_WhileTheLockIsAskedAboutAgainAndAgain_NeverFails() {
    Acquire().Dispose();
    using CancellationTokenSource stop = new();
    Task asking = Task.Run(() => {
      while (!stop.IsCancellationRequested) {
        ServerLock.IsHeld(_fs, _root);
        Thread.Sleep(1);
      }
    }, TestContext.Current.CancellationToken);

    try {
      for (int i = 0; i < 50; i++) {
        Acquire().Dispose();
      }
    }
    finally {
      stop.Cancel();
      await asking;
    }
  }

  [Fact]
  public void Acquire_HeldLock_Throws() {
    using ServerLock held = Acquire();

    Assert.Throws<ServerRunningException>(Acquire);
  }

  private LockProcess StartOther() {
    Assert.SkipUnless(
        OperatingSystem.IsLinux(), "Only Linux has locks of two kinds that ignore each other.");
    return LockProcess.Start(ServerLock.GetPath(_fs, _root));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Acquire_HeldByAProcessOfTheJavaSdk_ThrowsUntilItEnds(bool killed) {
    using LockProcess other = StartOther();
    Assert.True(other.Held);

    Assert.True(ServerLock.IsHeld(_fs, _root));
    Assert.Throws<ServerRunningException>(Acquire);

    if (killed) {
      other.Kill();
    } else {
      other.Dispose();
    }

    Assert.False(ServerLock.IsHeld(_fs, _root));
    Acquire().Dispose();
  }

  [Fact]
  public void Acquire_KeepsAProcessOfTheJavaSdkOut_AlsoAfterIsHeldAndARefusedAcquire() {
    using (Acquire()) {
      Assert.True(ServerLock.IsHeld(_fs, _root));
      Assert.Throws<ServerRunningException>(Acquire);

      using LockProcess other = StartOther();
      Assert.False(other.Held);
    }

    using LockProcess after = StartOther();
    Assert.True(after.Held);
  }
}
