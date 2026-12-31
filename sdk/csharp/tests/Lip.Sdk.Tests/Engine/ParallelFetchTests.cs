using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Lip.Sdk.Engine;
using Lip.Sdk.Git;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Tests.Git;
using OperationOptions = Lip.Sdk.Engine.OperationOptions;
using SdkEngine = Lip.Sdk.Engine.Engine;

namespace Lip.Sdk.Tests.Engine;

// REQ-WKS-006, REQ-WKS-008, REQ-WKS-009
/// Fetching side by side, sharing fetches, retrying and reading large archives from files.
public sealed class ParallelFetchTests {
  private static readonly TimeSpan s_patience = ConcurrentWorkspace.Patience;

  private readonly string _owner = "o" + Guid.NewGuid().ToString("N")[..12];

  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  private static ConformanceEngine Workspace(FakeGit git) {
    ConformanceEngine ws = new(serveBuilds: true) { Serve = git.Serve };
    ws.WriteState([]);
    return ws;
  }

  private static async Task<List<string>> Installed(ConformanceEngine ws) => [
    .. (await ws.Engine.PackagesAsync(Ct))
        .Where(p => p.Id.StartsWith("example.com/", StringComparison.Ordinal))
        .Select(p => p.Version),
  ];

  private string Repo(string name, string host = "example.com") => $"{host}/{_owner}/{name}";

  private static string Add(FakeGit git, string id, string version = "1.0.0", params string[] deps) {
    git.Add(id, version, new FixturePackage(
        id, version, Deps: [.. deps.Select(d => KeyValuePair.Create(d, "*"))]).Toml("server"));
    return id;
  }

  /// Holds the requests that match until count of them are under way at once.
  private static Func<bool> Overlap(FakeGit git, int count, Func<string, string, bool> matches) {
    int arrived = 0;
    bool timedOut = false;
    TaskCompletionSource all = ConcurrentWorkspace.Signal();
    git.Before = async (repo, body, ct) => {
      if (!matches(repo, body)) {
        return;
      }

      if (Interlocked.Increment(ref arrived) >= count) {
        all.TrySetResult();
      }

      try {
        await all.Task.WaitAsync(s_patience, ct);
      }
      catch (TimeoutException) {
        timedOut = true;
      }
    };
    return () => !timedOut && all.Task.IsCompleted;
  }

  // REQ-WKS-009
  [Fact]
  public async Task SeveralRequests_AreResolvedSideBySide() {
    FakeGit git = new();
    string a = Add(git, Repo("a"));
    string b = Add(git, Repo("b"));
    Func<bool> overlapped = Overlap(git, 2, (_, body) => body.Contains("ls-refs"));
    using ConformanceEngine ws = Workspace(git);

    await ws.Engine.InstallAsync([a, b], new OperationOptions(), Ct);

    Assert.True(overlapped());
    Assert.Equal(2, (await Installed(ws)).Count);
  }

  // REQ-WKS-009
  [Fact]
  public async Task GitFilesOfSeveralPackages_AreFetchedSideBySide() {
    FakeGit git = new();
    string a = Add(git, Repo("a"));
    string b = Add(git, Repo("b"));
    Func<bool> overlapped = Overlap(git, 2, (repo, body) => body.Contains(git.DataOf(repo)));
    using ConformanceEngine ws = Workspace(git);

    await ws.Engine.InstallAsync([a, b], new OperationOptions(), Ct);

    Assert.True(overlapped());
    Assert.Equal($"data of {a}", File.ReadAllText(ws.PathOf("pkgs/a/data")));
  }

  // REQ-WKS-009
  [Fact]
  public async Task SeveralRequests_ReportTheFirstError() {
    FakeGit git = new();
    string a = Repo("missing-a");
    string b = Repo("missing-b");
    git.Before = async (repo, _, ct) => {
      if (repo == a) {
        await Task.Delay(50, ct);
      }
    };
    using ConformanceEngine ws = Workspace(git);

    LipException ex = await Assert.ThrowsAnyAsync<LipException>(
        () => ws.Engine.InstallAsync([a, b], new OperationOptions(), Ct));
    Assert.Contains("missing-a", ex.Message);
    Assert.DoesNotContain("missing-b", ex.Message);
  }

  [Fact]
  public async Task Tags_AreReusedFromAPlanByTheNextOperationOnly() {
    FakeGit git = new();
    string a = Add(git, Repo("a"));
    using ConformanceEngine ws = Workspace(git);

    await ws.Engine.PlanAsync([a], false, Ct);
    Assert.Equal(1, git.Listings);
    await ws.Engine.InstallAsync([a], new OperationOptions(), Ct);
    Assert.Equal(1, git.Listings);

    Add(git, a, "1.1.0");
    await ws.Engine.UpdateAsync([a], new OperationOptions(), Ct);
    Assert.Equal(2, git.Listings);
    Assert.Equal("1.1.0", Assert.Single(await Installed(ws)));

    // Immutable objects are shared with other engines.
    int fetches = git.Fetches;
    using ConformanceEngine other = Workspace(git);
    await other.Engine.PlanAsync([a], false, Ct);
    Assert.Equal(fetches, git.Fetches);
  }

  // REQ-WKS-006
  [Fact]
  public async Task Preparation_FetchesGitFilesBeforeTheLock() {
    FakeGit git = new();
    string a = Add(git, Repo("a"));
    using ConformanceEngine ws = Workspace(git);
    TaskCompletionSource fetched = ConcurrentWorkspace.Signal();
    git.Before = (repo, body, _) => {
      if (body.Contains(git.DataOf(repo))) {
        fetched.TrySetResult();
      }

      return Task.CompletedTask;
    };
    SdkEngine engine = ws.Open(new EngineOptions("server", "win-x64", Concurrent: true));
    Task call;
    using (new FileStream(
        ws.PathOf(".lip/lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) {
      call = Task.Run(() => engine.InstallAsync([a], new OperationOptions(), Ct), Ct);
      await fetched.Task.WaitAsync(s_patience, Ct);
    }

    await call.WaitAsync(s_patience, Ct);
    Assert.Equal(1, git.Listings);
  }

  // REQ-WKS-008
  [Fact]
  public async Task CancellingOneOfTwoReadersOfACommit_LeavesTheOther() {
    FakeGit git = new();
    string a = Add(git, Repo("a"));
    TaskCompletionSource entered = ConcurrentWorkspace.Signal();
    TaskCompletionSource release = ConcurrentWorkspace.Signal();
    int trees = 0;
    git.Before = async (_, body, ct) => {
      if (body.Contains("deepen")) {
        Interlocked.Increment(ref trees);
        entered.TrySetResult();
        await release.Task.WaitAsync(ct);
      }
    };
    using ConformanceEngine first = Workspace(git);
    using ConformanceEngine second = Workspace(git);
    using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

    Task one = first.Engine.InstallAsync([a], new OperationOptions(), cancel.Token);
    await entered.Task.WaitAsync(s_patience, Ct);
    Task two = second.Engine.InstallAsync([a], new OperationOptions(), Ct);
    while (git.Listings < 2) {
      await Task.Delay(5, Ct);
    }

    await Task.Delay(100, Ct);
    await cancel.CancelAsync();
    LipException ex = await Assert.ThrowsAnyAsync<LipException>(() => one.WaitAsync(s_patience, Ct));
    Assert.Equal(ErrorCodes.PkgTaskCancelled, ex.Code);
    release.SetResult();
    await two.WaitAsync(s_patience, Ct);
    Assert.Equal(1, trees);
  }

  // REQ-WKS-008
  [Fact]
  public async Task SharedDownload_IsRequestedOnceAndStopsWhenAllCancel() {
    SharedWorkTable<string, int> table = new(keep: false);
    TaskCompletionSource<int> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    int runs = 0;
    CancellationToken inner = default;
    Task<int> Work(CancellationToken token) {
      Interlocked.Increment(ref runs);
      inner = token;
      return result.Task.WaitAsync(token);
    }

    using CancellationTokenSource one = new();
    using CancellationTokenSource two = new();
    Task<int> a = table.Run("k", Work, one.Token);
    Task<int> b = table.Run("k", Work, two.Token);
    await one.CancelAsync();
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
    Assert.False(inner.IsCancellationRequested);
    await two.CancelAsync();
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => b);
    Assert.True(inner.IsCancellationRequested);
    Assert.Equal(1, runs);

    Task<int> c = table.Run("k", Work, Ct);
    Task<int> d = table.Run("k", Work, Ct);
    result.SetResult(7);
    Assert.Equal(new[] { 7, 7 }, await Task.WhenAll(c, d));
    Assert.Equal(2, runs);
  }

  // REQ-WKS-008
  [Fact]
  public async Task SameUrlFromTwoEngines_IsDownloadedOnce() {
    using ConcurrentWorkspace ws = new([new("a", Asset: "same"), new("b", Asset: "same")]);
    ws.Barrier(["same"], hold: true);
    Task<string> a = ws.Outcome(ws.Open(), new("install", ["a"]), Ct);
    await ws.Reached.WaitAsync(s_patience, Ct);
    Task<string> b = ws.Outcome(ws.Open(), new("install", ["b"]), Ct);
    while (!ws.Ws.Queried.Contains(ConcurrentPackage.IdOf("b"))) {
      await Task.Delay(5, Ct);
    }

    await Task.Delay(100, Ct);
    ws.Release();
    Assert.Equal(["ok", "ok"], await Task.WhenAll(a, b).WaitAsync(s_patience, Ct));
    Assert.Equal(1, ws.RequestsFor("same"));
  }

  [Theory]
  [InlineData(429)]
  [InlineData(503)]
  public async Task BusyServer_IsRetried(int status) {
    using ConcurrentWorkspace ws = new([new("a")]);
    int attempts = 0;
    ws.Override = _ => {
      if (Interlocked.Increment(ref attempts) > 1) {
        return null;
      }

      HttpResponseMessage busy = ConcurrentWorkspace.Answer([], (HttpStatusCode)status);
      busy.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
      return busy;
    };

    Assert.Equal("ok", await ws.Outcome(ws.Open(false), new("install", ["a"]), Ct));
    Assert.Equal(2, attempts);
    Assert.Equal(HttpRetry.MaxWait, HttpRetry.Wait(
        new RetryConditionHeaderValue(TimeSpan.FromHours(1)), 0));
  }

  [Fact]
  public async Task UnreachableProxy_IsSkippedForTheRestOfTheOperation() {
    FakeGit git = new();
    string a = Add(git, Repo("a", "github.com"));
    string b = Add(git, Repo("b", "github.com"), "1.0.0", a);
    using ConformanceEngine ws = Workspace(git);
    ws.Serve = (request, ct) => request.RequestUri!.Host == "proxy.example"
        ? throw new HttpRequestException(HttpRequestError.ConnectionError, "refused")
        : git.Serve(request, ct);
    SdkEngine engine = ws.Open(new EngineOptions("server", "win-x64", "https://proxy.example/"));

    await engine.InstallAsync([b], new OperationOptions(), Ct);

    int proxied = ws.Requests.Count(r => r.StartsWith("https://proxy.example/", StringComparison.Ordinal));
    Assert.True(git.Listings + git.Fetches > 4);
    Assert.InRange(proxied, 1, 2);
  }

  [Fact]
  public async Task Setup_ReadsKeptPackagesAhead() {
    FakeGit git = new();
    string a = Repo("a");
    string b = Repo("b");
    foreach (string id in new[] { a, b }) {
      git.Add(id, "1.0.0", new FixturePackage(id, "1.0.0",
          Deps: [KeyValuePair.Create("minecraft", ">=1.26.61")]).Toml("server"));
      git.Add(id, "0.9.0", new FixturePackage(id, "0.9.0",
          Deps: [KeyValuePair.Create("minecraft", ">=1.26.60 <1.26.61")]).Toml("server"));
    }

    using ConformanceEngine ws = Workspace(git);
    ws.AcceptGame = true;
    await ws.Engine.InstallAsync([a, b], new OperationOptions(), Ct);
    Func<bool> overlapped = Overlap(git, 2, (_, body) => body.Contains("ls-refs"));

    await ws.Engine.SetupAsync(
        new Lip.Sdk.Engine.SetupRequest("1.26.61.1", "windows", false, null, []), new OperationOptions(), Ct);

    Assert.True(overlapped());
    Assert.Equal(["1.0.0", "1.0.0"], await Installed(ws));
  }

  private static byte[] Zip(CompressionLevel level, params (string Name, byte[] Content)[] entries) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach ((string name, byte[] content) in entries) {
        using Stream entry = zip.CreateEntry(name, level).Open();
        entry.Write(content);
      }
    }

    return stream.ToArray();
  }

  private static byte[] Noise(int length, int seed = 1) {
    byte[] bytes = new byte[length];
    new Random(seed).NextBytes(bytes);
    return bytes;
  }

  private static void AssertNoTemporaryFiles(string cache) {
    if (Directory.Exists(cache)) {
      Assert.Empty(Directory.GetFiles(cache, "*.tmp"));
    }
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public async Task LargeArchive_IsInstalledFromAFile(bool local, bool stored) {
    byte[] big = Noise((int)BlobStore.DefaultLargeFrom + 1024);
    byte[] inner = Zip(CompressionLevel.NoCompression, ("data", big));
    FixturePackage package = new("example.com/big", "1.0.0", AssetsToml:
        "[[variants.\"\".assets]]\ntype = \"self\"\nplace = [{ src = \"many/\", dest = \"many/\" }]\n"
        + "[[variants.\"\".assets]]\ntype = \"mcpack\"\nsrc = \"inner.zip\"\n");
    byte[] outer = Zip(stored ? CompressionLevel.NoCompression : CompressionLevel.Fastest, [
      ("lip.toml", package.Toml("server")),
      ("inner.zip", inner),
      .. Enumerable.Range(0, 40).Select(i => ($"many/d{i % 4}/f{i}", Encoding.UTF8.GetBytes($"{i}"))),
    ]);
    using ConformanceEngine ws = new();
    ws.WriteState([]);
    ws.PlanAsset = plan => Task.FromResult(
        new AssetPlanResult([new PlannedWrite("big", plan.Archive, "data")]));
    string request = "https://files.example/big.zip";
    if (local) {
      request = Path.Join(Path.GetDirectoryName(ws.Workspace)!, "big.zip");
      File.WriteAllBytes(request, outer);
    } else {
      ws.Serve = (message, _) => Task.FromResult<HttpResponseMessage?>(Ranged(message, outer));
    }

    await ws.Engine.InstallAsync([request], new OperationOptions(), Ct);

    Assert.True(big.AsSpan().SequenceEqual(File.ReadAllBytes(ws.PathOf("big"))));
    Assert.Equal("39", File.ReadAllText(ws.PathOf("many/d3/f39")));
    AssertNoTemporaryFiles(ws.CacheDir);
    await ws.Engine.CacheCleanAsync(Ct);
  }

  private static HttpResponseMessage Ranged(HttpRequestMessage request, byte[] body) {
    if (request.Headers.Range?.Ranges.FirstOrDefault() is { From: long from, To: long to }) {
      HttpResponseMessage part = ConcurrentWorkspace.Answer(
          body[(int)from..(int)(to + 1)], HttpStatusCode.PartialContent);
      part.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, body.Length);
      return part;
    }

    HttpResponseMessage whole = ConcurrentWorkspace.Answer(body);
    whole.Headers.AcceptRanges.Add("bytes");
    return whole;
  }

  [Fact]
  public async Task LargeLocalContent_IsStreamedToTheStore() {
    byte[] big = Noise((int)BlobStore.DefaultLargeFrom + 1024);
    FixturePackage package = new("example.com/content", "1.0.0");
    using ConformanceEngine ws = new();
    ws.WriteState([]);
    string incoming = Path.Join(Path.GetDirectoryName(ws.Workspace)!, "content.bin");
    File.WriteAllText(incoming, "raw");
    ws.ProvideLocal = _ => new ProvidedPackage(package.Toml("server"), new OneFile(big), true);

    await ws.Engine.InstallAsync([incoming], new OperationOptions(), Ct);

    Assert.True(big.AsSpan().SequenceEqual(File.ReadAllBytes(ws.PathOf(package.File))));
    string kept = Assert.Single(Directory.GetFiles(ws.PathOf(".lip/local")));
    Assert.Equal(Path.GetFileName(kept), Convert.ToHexStringLower(
        System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(kept))));
    AssertNoTemporaryFiles(ws.CacheDir);
  }

  [Fact]
  public async Task ManyFiles_AreUndoneWhenALaterHookFails() {
    FixturePackage package = new("example.com/many", "1.0.0", Hook: "fail", AssetsToml:
        "[[variants.\"\".assets]]\ntype = \"self\"\nplace = [{ src = \"many/\", dest = \"many/\" }]\n");
    using ConformanceEngine ws = new();
    ws.WriteState([]);
    ws.WriteFile("many/f3", "before");
    int seen = 0;
    ws.RunHook = _ => {
      seen = Directory.GetFiles(ws.PathOf("many")).Count(f => !f.Contains(".bak"));
      return Task.FromResult(1);
    };
    string zip = Path.Join(Path.GetDirectoryName(ws.Workspace)!, "many.zip");
    File.WriteAllBytes(zip, Zip(CompressionLevel.Fastest, [
      ("lip.toml", package.Toml("server")),
      .. Enumerable.Range(0, 100).Select(i => ($"many/f{i}", Noise(100, i))),
    ]));

    LipException ex = await Assert.ThrowsAnyAsync<LipException>(
        () => ws.Engine.InstallAsync([zip], new OperationOptions(), Ct));

    Assert.Equal(ErrorCodes.PkgHookFailed, ex.Code);
    Assert.Equal(100, seen);
    Assert.Equal("before", File.ReadAllText(Assert.Single(Directory.GetFiles(ws.PathOf("many")))));
  }

  [Fact]
  public async Task ExtractedContentBeyondTheBudget_GoesToTemporaryFiles() {
    using ConformanceEngine ws = new();
    OperationScope scope = new(Ct, new BlobStore(new FileSystem(), ws.CacheDir) {
      LargeFrom = 100_000,
      MemoryBudget = 150_000,
      SpillFrom = 1000,
    });
    scope.Enter();
    try {
      (string, byte[])[] files = [.. Enumerable.Range(0, 10).Select(i => ($"f{i}", Noise(40_000, i)))];
      ZipSource source = new(Zip(CompressionLevel.Fastest, files));
      await source.Prefetch(files.Select(f => f.Item1));
      Assert.Equal(7, Directory.GetFiles(ws.CacheDir, "*.tmp").Length);
      foreach ((string name, byte[] content) in files) {
        await using Stream stream = await source.OpenRead(name);
        Assert.Equal(content, await Lip.Sdk.Sources.ArchiveStreams.ReadAll(stream, Ct));
      }
    }
    finally {
      await scope.End();
    }

    AssertNoTemporaryFiles(ws.CacheDir);
  }

  [Fact]
  public async Task StoredEntry_IsReadAsAWindow() {
    byte[] content = Noise(5000);
    ZipSource stored = new(Zip(CompressionLevel.NoCompression, ("a", [1, 2]), ("b", content)));
    Blob window = Assert.IsAssignableFrom<Blob>(stored.StoredWindow("b"));
    Assert.Equal(content, await window.ToArrayAsync(Ct));
    Assert.Null(new ZipSource(Zip(CompressionLevel.Optimal, ("b", new byte[5000]))).StoredWindow("b"));
  }

  // REQ-WKS-009
  [Fact]
  public async Task ParallelExtraction_ReportsTheFirstDamagedFile() {
    byte[] zip = Mcmod.Archives.ZipSourceTests.Zip(
        [.. Enumerable.Range(0, 20).Select(i => ($"f{i}", "content content"))]);
    Mcmod.Archives.ZipSourceTests.CorruptData(zip, "f17");
    Mcmod.Archives.ZipSourceTests.CorruptData(zip, "f11");
    ZipSource source = new(zip);
    InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(
        () => source.Prefetch(source.Keys));
    Assert.Contains("'f11'", ex.Message);
  }

  private sealed class OneFile(byte[] content) : IStreamArchiveReader {
    public IReadOnlyList<string> Files() => ["data"];

    public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) =>
        Task.FromResult(content);

    public Task<Stream> OpenStreamAsync(string file, CancellationToken cancellationToken = default) =>
        Task.FromResult<Stream>(new MemoryStream(content, writable: false));

    public void Dispose() { }
  }

  /// Repositories served over git protocol version 2, each commit holding lip.toml and data.
  private sealed class FakeGit {
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, string>> _tags = new();
    private readonly ConcurrentDictionary<string, (GitObjectType Type, byte[] Content)> _objects = new();
    private readonly ConcurrentDictionary<string, string> _trees = new();
    private readonly ConcurrentDictionary<string, string> _data = new();
    private int _listings;
    private int _fetches;

    public Func<string, string, CancellationToken, Task>? Before { get; set; }

    public int Listings => _listings;

    public int Fetches => _fetches;

    public string DataOf(string repo) => _data.GetValueOrDefault(repo, "none");

    private string Put(GitObjectType type, byte[] content) {
      string id = PackBuilder.ObjectId(type, content);
      _objects[id] = (type, content);
      return id;
    }

    public void Add(string repo, string version, byte[] manifest) {
      string data = Put(GitObjectType.Blob, Encoding.UTF8.GetBytes($"data of {repo}"));
      string toml = Put(GitObjectType.Blob, manifest);
      string tree = Put(GitObjectType.Tree,
          PackBuilder.Tree(("100644", "data", data), ("100644", "lip.toml", toml)));
      string commit = Put(GitObjectType.Commit, PackBuilder.Commit(tree));
      _trees[commit] = tree;
      _data[repo] = data;
      _tags.GetOrAdd(repo, _ => new())[$"refs/tags/v{version}"] = commit;
    }

    public async Task<HttpResponseMessage?> Serve(HttpRequestMessage request, CancellationToken ct) {
      string url = request.RequestUri!.AbsoluteUri;
      int end = url.IndexOf(".git/", StringComparison.Ordinal);
      if (end < 0) {
        return null;
      }

      string repo = url["https://".Length..end];
      string body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
      if (Before is not null) {
        await Before(repo, body, ct);
      }

      if (!_tags.TryGetValue(repo, out ConcurrentDictionary<string, string>? tags)) {
        return ConcurrentWorkspace.Answer(null);
      }

      if (body.Contains("command=ls-refs")) {
        Interlocked.Increment(ref _listings);
        return ConcurrentWorkspace.Answer(PackBuilder.PktLines(
            [.. tags.Select(t => (object)$"{t.Value} {t.Key}"), "FLUSH"]));
      }

      Interlocked.Increment(ref _fetches);
      PackBuilder pack = new();
      foreach (System.Text.RegularExpressions.Match want in
          System.Text.RegularExpressions.Regex.Matches(body, "want ([0-9a-f]{40})")) {
        string id = want.Groups[1].Value;
        pack.AddObject(_objects[id].Type, _objects[id].Content);
        if (_trees.TryGetValue(id, out string? tree)) {
          pack.AddObject(GitObjectType.Tree, _objects[tree].Content);
        }
      }

      return ConcurrentWorkspace.Answer(PackBuilder.FetchResponse(pack.Build()));
    }
  }
}
