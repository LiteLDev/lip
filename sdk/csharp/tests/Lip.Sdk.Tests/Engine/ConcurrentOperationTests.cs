using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using SdkEngine = Lip.Sdk.Engine.Engine;

namespace Lip.Sdk.Tests.Engine;

// REQ-WKS-006, REQ-WKS-007, REQ-WKS-008, REQ-WKS-009
/// Preparing, waiting and isolation of concurrent operations beside the cases of
/// tests/sdk/conformance/engine/concurrency.json (protocol/lip-sdk.3.scd, "Concurrent
/// operations").
public sealed class ConcurrentOperationTests {
  private static readonly TimeSpan s_patience = ConcurrentWorkspace.Patience;

  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  private static ConcurrentCall Call(string op, params string[] requests) => new(op, requests);

  private static Task<string> Start(ConcurrentWorkspace ws, SdkEngine engine, ConcurrentCall call) =>
      Task.Run(() => ws.Outcome(engine, call, Ct), Ct);

  /// Waits until the asset is requested, failing when the call ends before.
  private static async Task AwaitArrival(ConcurrentWorkspace ws, string asset, Task<string> call) {
    await Task.WhenAny(ws.Arrived(asset), call).WaitAsync(s_patience, Ct);
    Assert.True(ws.Arrived(asset).IsCompleted, $"'{asset}' was not downloaded.\n{ws.Explain}");
  }

  /// Asserts that a call is still waiting after a while.
  private static async Task AssertWaiting(ConcurrentWorkspace ws, Task<string> call) {
    await Task.WhenAny(call, Task.Delay(150, Ct));
    Assert.False(call.IsCompleted, $"The call did not wait.\n{ws.Explain}");
  }

  private static async Task AssertOk(ConcurrentWorkspace ws, Task<string> call) {
    string outcome = await call.WaitAsync(s_patience, Ct);
    Assert.True(outcome == "ok", $"{outcome}\n{ws.Explain}");
  }

  // REQ-WKS-006
  [Fact]
  public async Task Preparation_IsSkippedWhileALeftoverJournalExists() {
    using ConcurrentWorkspace ws = new([new("a")]);
    ws.Ws.WriteFile("leftover", "x");
    ws.Ws.WriteFile(".lip/journal",
        "{\"op\":\"Begin\",\"path\":\"\",\"to\":\"2026-01-01T00:00:00Z\"}\n"
        + "{\"op\":\"CreateFile\",\"path\":\"leftover\"}\n");
    bool? recoveredFirst = null;
    ws.Override = _ => {
      recoveredFirst ??= !File.Exists(ws.Ws.PathOf(".lip/journal"))
          && !File.Exists(ws.Ws.PathOf("leftover"));
      return null;
    };

    FileStream held = ws.HoldLock();
    Task<string> call = Start(ws, ws.Open(), Call("install", "a"));
    try {
      await AssertWaiting(ws, call);
      Assert.Equal(0, ws.Ws.AssetRequests);
      Assert.Empty(ws.Ws.Queried);
    }
    finally {
      held.Dispose();
    }

    await AssertOk(ws, call);
    Assert.True(recoveredFirst);
    ws.AssertConsistent();
  }

  // REQ-WKS-006
  [Theory]
  [InlineData("install")]
  [InlineData("update")]
  [InlineData("setup")]
  public async Task Preparation_WritesNothingAndAsksNoHost(string op) {
    ConcurrentPackage package = new("a", "1.1.0", Hook: "ok", ExtraAsset: "mcpack");
    using ConcurrentWorkspace ws = new(
        [package], op == "update" ? [new ConcurrentPackage("a", Asset: "old")] : []);
    ws.Ws.AcceptGame = true;
    SortedDictionary<string, string> before = ws.Snapshot();
    SdkEngine engine = ws.Open();

    FileStream held = ws.HoldLock();
    Task<string> call = op == "setup"
        ? Task.Run(async () => {
          try {
            await engine.SetupAsync(
                new SetupRequest("1.26.61.1", "windows", false, null, [package.Id]),
                new OperationOptions(), Ct);
            return "ok";
          }
          catch (LipException ex) {
            ws.Errors.Enqueue(ex.ToString());
            return ex.Code;
          }
        }, Ct)
        : Start(ws, engine, Call(op, "a"));
    try {
      await AwaitArrival(ws, "a-extra", call);
      await AssertWaiting(ws, call);
      Assert.Empty(ws.Ws.HostCalls);
      Assert.Equal(before, ws.Snapshot());
    }
    finally {
      held.Dispose();
    }

    await AssertOk(ws, call);
    Assert.Contains("Confirmer.confirmHooks", ws.Ws.HostCalls);
    Assert.Contains("AssetHandler.planInstall", ws.Ws.HostCalls);
    if (op == "setup") {
      Assert.Contains("GameProvider.install", ws.Ws.HostCalls);
    }

    Assert.Equal(1, ws.RequestsFor("a"));
  }

  // REQ-WKS-006
  [Fact]
  public async Task Preparation_KeepsNoLocalContentBeforeTheLock() {
    using ConcurrentWorkspace ws = new([]);
    string incoming = Path.Join(Path.GetDirectoryName(ws.Ws.Workspace)!, "content.bin");
    File.WriteAllText(incoming, "raw");
    byte[] manifest = new FixturePackage(
        "example.com/content", "1.0.0", Assets: ["zip"]).Toml("server");
    ws.Ws.ProvideLocal = _ => new ProvidedPackage(manifest, new BytesArchive(), LocalStore: true);
    SortedDictionary<string, string> before = ws.Snapshot();

    FileStream held = ws.HoldLock();
    Task call = Task.Run(
        () => ws.Open().InstallAsync([incoming], new OperationOptions(), Ct), Ct);
    try {
      await Task.WhenAny(ws.Arrived("content-zip"), call).WaitAsync(s_patience, Ct);
      Assert.True(ws.Arrived("content-zip").IsCompleted, call.Exception?.ToString());
      await Task.Delay(100, Ct);
      Assert.Equal(before, ws.Snapshot());
    }
    finally {
      held.Dispose();
    }

    await call.WaitAsync(s_patience, Ct);
    Assert.Single(Directory.GetFiles(ws.Ws.PathOf(".lip/local")));
  }

  // REQ-WKS-007
  [Theory]
  [InlineData("install", false)]
  [InlineData("update", false)]
  [InlineData("uninstall", false)]
  [InlineData("setup", false)]
  [InlineData("adopt", false)]
  [InlineData("recover", false)]
  [InlineData("releaseLocalOwner", false)]
  [InlineData("install", true)]
  [InlineData("update", true)]
  [InlineData("uninstall", true)]
  [InlineData("setup", true)]
  [InlineData("adopt", true)]
  [InlineData("recover", true)]
  [InlineData("releaseLocalOwner", true)]
  public async Task WaitingCall_ProceedsOnceTheLockIsReleased(string op, bool inProcess) {
    using ConcurrentWorkspace ws = new(
        [new("a", "1.1.0"), new("b"), new("holder", Hook: "hold")], [new("a", Asset: "old")]);
    ConcurrentCall call = op switch {
      "install" or "setup" => Call(op, "b"),
      "update" or "uninstall" => Call(op, "a"),
      _ => Call(op),
    };

    Func<Task> release = await Hold(ws, inProcess);
    Task<string> waiting = Start(ws, ws.Open(), call);
    try {
      await AssertWaiting(ws, waiting);
    }
    finally {
      await release();
    }

    await AssertOk(ws, waiting);
    if (op is "install" or "setup") {
      Assert.Contains("b@1.0.0", ws.Installed());
    } else if (op == "update") {
      Assert.Contains("a@1.1.0", ws.Installed());
    } else if (op == "uninstall") {
      Assert.DoesNotContain("a@1.0.0", ws.Installed());
    }

    ws.AssertConsistent();
  }

  /// Holds the lock through another process's handle or through an operation of this process
  /// that waits in its hook command.
  private static async Task<Func<Task>> Hold(ConcurrentWorkspace ws, bool inProcess) {
    if (!inProcess) {
      FileStream held = ws.HoldLock();
      return () => {
        held.Dispose();
        return Task.CompletedTask;
      };
    }

    TaskCompletionSource entered = ConcurrentWorkspace.Signal();
    TaskCompletionSource leave = ConcurrentWorkspace.Signal();
    ws.Hook = async command => {
      if (command == "hold") {
        entered.TrySetResult();
        await leave.Task;
      }

      return 0;
    };
    Task<string> holder = Start(ws, ws.Open(), Call("install", "holder"));
    await Task.WhenAny(entered.Task, holder).WaitAsync(s_patience, Ct);
    Assert.True(entered.Task.IsCompleted, ws.Explain);
    return () => {
      leave.TrySetResult();
      return AssertOk(ws, holder);
    };
  }

  // REQ-WKS-007
  [Fact]
  public async Task WaitingCalls_GetTheLockInArrivalOrder() {
    string[] names = ["p1", "p2", "p3", "p4"];
    using ConcurrentWorkspace ws = new([
      new("holder", Hook: "hold"),
      .. names.Select(n => new ConcurrentPackage(n, Hook: n)),
    ]);
    Func<Task> release = await Hold(ws, inProcess: true);
    Func<string, Task<int>> holding = ws.Hook!;
    ConcurrentQueue<string> order = new();
    ws.Hook = command => {
      order.Enqueue(command);
      return holding(command);
    };

    List<Task<string>> waiting = [];
    try {
      foreach (string name in names) {
        Task<string> call = Start(ws, ws.Open(), Call("install", name));
        waiting.Add(call);
        await AwaitArrival(ws, name, call);
        await AssertWaiting(ws, call);
      }
    }
    finally {
      await release();
    }

    foreach (Task<string> call in waiting) {
      await AssertOk(ws, call);
    }

    Assert.Equal(names, order);
  }

  // REQ-WKS-007
  [Theory]
  [InlineData("install", false)]
  [InlineData("uninstall", false)]
  [InlineData("adopt", false)]
  [InlineData("install", true)]
  [InlineData("uninstall", true)]
  [InlineData("recover", true)]
  public async Task CancellingAWaitingCall_ChangesNothing(string op, bool inProcess) {
    using ConcurrentWorkspace ws = new(
        [new("b"), new("holder", Hook: "hold")], [new("a", Asset: "old")]);
    Func<Task> release = await Hold(ws, inProcess);
    using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
    ConcurrentCall call = op switch {
      "install" => Call(op, "b"),
      "uninstall" => Call(op, "a"),
      _ => Call(op),
    };
    SdkEngine engine = ws.Open();
    Task<string> waiting = Task.Run(() => ws.Outcome(engine, call, cancel.Token), Ct);
    try {
      if (op == "install") {
        await AwaitArrival(ws, "b", waiting);
      }

      await AssertWaiting(ws, waiting);
      await cancel.CancelAsync();
      Assert.Equal(ErrorCodes.PkgTaskCancelled, await waiting.WaitAsync(s_patience, Ct));
    }
    finally {
      await release();
    }

    Assert.Equal(inProcess ? ["a@1.0.0", "holder@1.0.0"] : ["a@1.0.0"], ws.Installed());
    ws.AssertConsistent();
    await AssertOk(ws, Start(ws, ws.Open(), Call("install", "b")));
  }

  // REQ-WKS-007
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task DefaultMode_FailsAtOnce(bool inProcess) {
    using ConcurrentWorkspace ws = new([new("b"), new("holder", Hook: "hold")]);
    Func<Task> release = await Hold(ws, inProcess);
    try {
      SdkEngine engine = ws.Ws.Open(new EngineOptions("server", ConformanceEngine.Platform));
      Assert.Equal(
          ErrorCodes.PkgWorkspaceLocked,
          await Start(ws, engine, Call("install", "b")).WaitAsync(s_patience, Ct));
      Assert.Equal(0, ws.RequestsFor("b"));
    }
    finally {
      await release();
    }
  }

  // REQ-WKS-007
  [Fact]
  public async Task DryRunAndPlan_TakeNoLock() {
    using ConcurrentWorkspace ws = new([new("b")]);
    using FileStream held = ws.HoldLock();
    SdkEngine engine = ws.Open();
    string[] requests = [ConcurrentPackage.IdOf("b")];
    Assert.Single(await engine.PlanAsync(requests, false, Ct).WaitAsync(s_patience, Ct));
    await engine.InstallAsync(requests, new OperationOptions(DryRun: true), Ct)
        .WaitAsync(s_patience, Ct);
  }

  // REQ-WKS-007
  [Fact]
  public async Task PreparationError_IsDiscarded() {
    using ConcurrentWorkspace ws = new([new("a")]);
    int attempts = 0;
    ws.Override = _ => Interlocked.Increment(ref attempts) == 1
        ? ConcurrentWorkspace.Answer(null, HttpStatusCode.InternalServerError)
        : null;

    await AssertOk(ws, Start(ws, ws.Open(), Call("install", "a")));
    Assert.Equal(2, attempts);
  }

  // REQ-WKS-007
  [Fact]
  public async Task PreparationResolutionError_IsDiscarded() {
    using ConcurrentWorkspace ws = new([new("a")]);
    int queries = 0;
    ws.Ws.BeforeQuery = _ => Interlocked.Increment(ref queries) == 1
        ? throw new LipException(ErrorCodes.PkgDownloadFailed, "Unavailable for now.")
        : Task.CompletedTask;

    await AssertOk(ws, Start(ws, ws.Open(), Call("install", "a")));
  }

  // REQ-WKS-007
  [Fact]
  public async Task CarryingOut_ReusesWhatPreparingRead() {
    using ConcurrentWorkspace ws = new([new("a")]);
    await AssertOk(ws, Start(ws, ws.Open(), Call("install", "a")));
    Assert.Equal(1, ws.Ws.PackageReads);
  }

  // REQ-WKS-008
  [Fact]
  public async Task CancellingWhileHoldingTheLock_UndoesOnlyThatCall() {
    using ConcurrentWorkspace ws = new([new("a", Hook: "stop"), new("b")]);
    using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
    TaskCompletionSource entered = ConcurrentWorkspace.Signal();
    ws.Hook = async _ => {
      entered.TrySetResult();
      await Task.Delay(Timeout.Infinite, cancel.Token).ContinueWith(_ => { }, TaskScheduler.Default);
      return 0;
    };

    SdkEngine engine = ws.Open();
    Task<string> first = Task.Run(() => ws.Outcome(engine, Call("install", "a"), cancel.Token), Ct);
    await Task.WhenAny(entered.Task, first).WaitAsync(s_patience, Ct);
    Task<string> second = Start(ws, engine, Call("install", "b"));
    try {
      await AssertWaiting(ws, second);
    }
    finally {
      await cancel.CancelAsync();
    }

    Assert.Equal(ErrorCodes.PkgTaskCancelled, await first.WaitAsync(s_patience, Ct));
    await AssertOk(ws, second);
    Assert.Equal(["b@1.0.0"], ws.Installed());
    ws.AssertConsistent();
  }

  // REQ-WKS-009
  [Fact]
  public async Task FailedFetch_EndsItsProgressAndLeavesNoTemporaryFile() {
    using ConcurrentWorkspace ws = new([new("a"), new("b", Missing: true), new("c")]);
    Assert.Equal(
        ErrorCodes.PkgDownloadFailed,
        await Start(ws, ws.Open(concurrent: false), Call("install", "a", "b", "c")));
    foreach (IGrouping<string, Progress> bar in ws.Ws.ProgressRecords.GroupBy(p => p.Id)) {
      Assert.True(bar.Last().Done, $"The progress {bar.Key} did not end.");
    }

    if (Directory.Exists(ws.Ws.CacheDir)) {
      Assert.Empty(Directory.GetFiles(ws.Ws.CacheDir, "*.tmp"));
    }
  }

  // REQ-WKS-009
  [Fact]
  public async Task DefaultMode_CallsHostInterfacesOneAtATime() {
    string[] names = ["a", "b", "c", "d", "e"];
    using ConcurrentWorkspace ws = new(names.Select(n => new ConcurrentPackage(n, ExtraAsset: "mcpack")));
    int active = 0;
    int most = 0;
    async Task Enter() {
      int now = Interlocked.Increment(ref active);
      InterlockedMax(ref most, now);
      await Task.Delay(5, Ct);
      Interlocked.Decrement(ref active);
    }

    ws.Ws.BeforeQuery = _ => Enter();
    ws.Ws.PlanAsset = async _ => {
      await Enter();
      return new AssetPlanResult([]);
    };
    await AssertOk(ws, Start(ws, ws.Open(concurrent: false), Call("install", names)));
    Assert.Equal(1, most);
  }

  private static void InterlockedMax(ref int target, int value) {
    int seen = Volatile.Read(ref target);
    while (value > seen) {
      int before = Interlocked.CompareExchange(ref target, value, seen);
      if (before == seen) {
        return;
      }

      seen = before;
    }
  }

  private sealed class BytesArchive : IArchiveReader {
    public IReadOnlyList<string> Files() => ["data"];

    public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) =>
        Task.FromResult(Encoding.UTF8.GetBytes("content"));

    public void Dispose() { }
  }
}
