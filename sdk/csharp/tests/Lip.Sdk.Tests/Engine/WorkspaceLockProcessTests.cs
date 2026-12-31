using Lip.Sdk.Engine;
using Lip.Sdk.Tests.PackageFile;
using SdkEngine = Lip.Sdk.Engine.Engine;

namespace Lip.Sdk.Tests.Engine;

// REQ-WKS-007, INV-WKS-003
/// The workspace lock against a process that uses the SDK for Java (protocol/lip-workspace.7.scd,
/// "Workspace lock").
public sealed class WorkspaceLockProcessTests : IDisposable {
  private static readonly TimeSpan s_patience = ConcurrentWorkspace.Patience;

  private readonly ConcurrentWorkspace _ws =
      new([new("a"), new("holder", Hook: "hold")], installed: [new("old")]);

  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  private string LockPath => _ws.Ws.PathOf(".lip/lock");

  public void Dispose() => _ws.Dispose();

  private static void SkipWhereLocksAreOneKind() => Assert.SkipUnless(
      OperatingSystem.IsLinux(), "Only Linux has locks of two kinds that ignore each other.");

  private LockProcess StartHolder() {
    LockProcess holder = LockProcess.Start(LockPath);
    Assert.True(holder.Held);
    return holder;
  }

  private Task<string> Start(
      SdkEngine engine, string op, string request, CancellationToken? token = null) =>
      Task.Run(() => _ws.Outcome(engine, new ConcurrentCall(op, [request]), token ?? Ct), Ct);

  private async Task AssertWaiting(Task<string> call) {
    await Task.WhenAny(call, Task.Delay(150, Ct));
    Assert.False(call.IsCompleted, $"The call did not wait.\n{_ws.Explain}");
  }

  [Theory]
  [InlineData("install", "a")]
  [InlineData("uninstall", "old")]
  [InlineData("setup", "a")]
  [InlineData("adopt", "a")]
  [InlineData("recover", "a")]
  [InlineData("releaseLocalOwner", "a")]
  public async Task Held_CallFailsAtOnce(string op, string request) {
    SkipWhereLocksAreOneKind();
    SdkEngine engine = _ws.Open(concurrent: false);

    using (StartHolder()) {
      Assert.Equal(ErrorCodes.PkgWorkspaceLocked, await Start(engine, op, request));
    }

    Assert.Equal("ok", await Start(engine, op, request));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Held_ConcurrentCallWaitsUntilTheProcessReleasesItOrIsKilled(bool killed) {
    SkipWhereLocksAreOneKind();
    using LockProcess holder = StartHolder();
    Task<string> call = Start(_ws.Open(), "install", "a");
    await AssertWaiting(call);

    if (killed) {
      holder.Kill();
    } else {
      holder.Dispose();
    }

    Assert.Equal("ok", await call.WaitAsync(s_patience, Ct));
    _ws.AssertConsistent();
  }

  [Fact]
  public async Task Held_CancellingAWaitingCallChangesNothing() {
    SkipWhereLocksAreOneKind();
    SortedDictionary<string, string> before = _ws.Snapshot();
    using CancellationTokenSource cancel = new();
    using (StartHolder()) {
      Task<string> call = Start(_ws.Open(), "uninstall", "old", cancel.Token);
      await AssertWaiting(call);
      await cancel.CancelAsync();
      Assert.Equal(ErrorCodes.PkgTaskCancelled, await call.WaitAsync(s_patience, Ct));
    }

    Assert.Equal(before, _ws.Snapshot());
    Assert.Equal("ok", await Start(_ws.Open(), "uninstall", "old"));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RunningOperation_KeepsTheProcessOut_AlsoAfterARefusedCall(bool concurrent) {
    SkipWhereLocksAreOneKind();
    TaskCompletionSource entered = ConcurrentWorkspace.Signal();
    TaskCompletionSource release = ConcurrentWorkspace.Signal();
    _ws.Hook = async _ => {
      entered.SetResult();
      await release.Task;
      return 0;
    };
    Task<string> call = Start(_ws.Open(concurrent), "install", "holder");
    try {
      await entered.Task.WaitAsync(s_patience, Ct);
      Assert.Equal(
          ErrorCodes.PkgWorkspaceLocked, await Start(_ws.Open(concurrent: false), "install", "a"));
      using LockProcess other = LockProcess.Start(LockPath);
      Assert.False(other.Held, "The other process took the lock of a running operation.");
    }
    finally {
      release.SetResult();
    }

    Assert.Equal("ok", await call.WaitAsync(s_patience, Ct));
    using LockProcess after = StartHolder();
  }
}
