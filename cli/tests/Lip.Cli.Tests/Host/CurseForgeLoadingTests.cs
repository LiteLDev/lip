using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using Lip.Cli.Host;
using Lip.Cli.Internal;
using Lip.Cli.Modules.CurseForge;
using Lip.Cli.Tests.Infrastructure;
using Lip.Cli.Tests.Tui;
using Lip.Sdk;
using Lip.Sdk.Host;
using CliCurseForge = Lip.Cli.Modules.CurseForge.CurseForge;

namespace Lip.Cli.Tests.Host;

/// Reading the packages of a CurseForge project (protocol/lip-package.7.scd, "CurseForge").
public sealed class CurseForgeLoadingTests {
  private readonly ConcurrentQueue<string> _requests = new();
  private readonly RootedEnvironment _env;
  private Func<string, CancellationToken, Task> _before = (_, _) => Task.CompletedTask;
  private int _files = 3;
  private int? _total;
  private int _gameId = 78022;
  private readonly ConcurrentDictionary<string, HttpStatusCode> _failures = new();

  public CurseForgeLoadingTests() {
    _env = new RootedEnvironment(Path.GetTempPath(), new FakeHttpHandler(Answer));
  }

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  private static string Page(int index) => $"files?index={index}";

  /// name is "project" or "files?index=N".
  private async Task<HttpResponseMessage> Answer(HttpRequestMessage request, CancellationToken ct) {
    Uri uri = request.RequestUri!;
    int index = uri.AbsolutePath.EndsWith("/files", StringComparison.Ordinal)
        ? int.Parse(HttpUtility.ParseQueryString(uri.Query)["index"]!)
        : -1;
    string name = index < 0 ? "project" : Page(index);
    _requests.Enqueue(name);
    await _before(name, ct);
    if (_failures.TryGetValue(name, out HttpStatusCode status)) {
      return new HttpResponseMessage(status);
    }

    string body = index < 0
        ? JsonSerializer.Serialize(new { data = new { id = 7, gameId = _gameId, name = "P" } })
        : JsonSerializer.Serialize(new Dictionary<string, object?>(
            _total is int total
                ? [new("pagination", new { index, pageSize = 50, totalCount = total })]
                : []) {
          ["data"] = Enumerable.Range(index, Math.Clamp(_files - index, 0, 50)).Select(i => new {
            id = i + 1,
            isAvailable = true,
            fileName = $"f{i}.mcaddon",
            releaseType = 1,
            downloadUrl = $"https://edge.forgecdn.net/f{i}.mcaddon",
          }).ToArray(),
        });
    return new HttpResponseMessage(HttpStatusCode.OK) {
      Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };
  }

  private CliSourceProvider Provider(string key = "key") => new(new FileSystem(), _env, key);

  private CurseForgeClient Client(string key = "key") =>
      CliCurseForge.Open(key, new HostServices(_env));

  private static async Task<IReadOnlyList<string>> List(
      CliSourceProvider provider, CancellationToken? ct = null) => [
    .. (await provider.ListVersionsAsync(
        new SourceQuery("curseforge.com/7", "", "server", "win-x64"), ct ?? Token))
        .Select(v => v.Version),
  ];

  private static string[] Expected(int files) =>
      [.. Enumerable.Range(1, files).Reverse().Select(i => $"{i}.0.0")];

  private int ProjectReads => _requests.Count(r => r == "project");

  [Fact]
  public async Task ProjectAndFirstPage_AreReadTogether() {
    // REQ-WKS-009
    Rendezvous together = new(2);
    _before = (_, ct) => together.Arrive(ct);

    Assert.Equal(Expected(3), await List(Provider()));
  }

  [Theory]
  [InlineData(220, 220)]
  [InlineData(200, 200)]
  [InlineData(220, 100)]
  [InlineData(120, 400)]
  public async Task RemainingPages_AreReadTogether_WhenTheTotalIsKnown(int files, int total) {
    // REQ-WKS-009
    _files = files;
    _total = total;
    Rendezvous together = new(2);
    _before = (name, ct) => name is "project" or "files?index=0"
        ? Task.CompletedTask
        : together.Arrive(ct);

    Assert.Equal(Expected(files), await List(Provider()));
  }

  [Theory]
  [InlineData(0, null)]
  [InlineData(100, null)]
  [InlineData(100, 100)]
  [InlineData(50, 50)]
  [InlineData(130, 10)]
  public async Task Pages_AreReadUntilOneIsShort(int files, int? total) {
    _files = files;
    _total = total;

    Assert.Equal(Expected(files), await List(Provider()));
    Assert.Equal(
        Enumerable.Range(0, (files / 50) + 1).Select(i => Page(i * 50)).Order(),
        _requests.Where(r => r != "project").Order());
  }

  [Fact]
  public async Task Errors_AreThoseOfReadingInOrder() {
    // REQ-WKS-009
    _gameId = 432;
    _failures[Page(0)] = HttpStatusCode.InternalServerError;
    LipException project = await Assert.ThrowsAsync<LipException>(() => List(Provider()));
    Assert.Contains("not one of Minecraft Bedrock", project.Message);

    _gameId = 78022;
    _failures.Clear();
    _files = 300;
    _total = 300;
    _failures[Page(50)] = HttpStatusCode.InternalServerError;
    _failures[Page(100)] = HttpStatusCode.InternalServerError;
    _before = (name, ct) => name == Page(50) ? Task.Delay(100, ct) : Task.CompletedTask;
    LipException page = await Assert.ThrowsAsync<LipException>(() => List(Provider()));
    Assert.Contains("index=50&", page.Message);
  }

  [Fact]
  public async Task AFailurePastTheLastPage_IsIgnored() {
    _files = 80;
    _total = 300;
    _failures[Page(150)] = HttpStatusCode.InternalServerError;

    Assert.Equal(Expected(80), await List(Provider()));
  }

  [Fact]
  public async Task LoadedProjects_AreSharedInTheProcess() {
    Assert.Equal(Expected(3), await List(Provider()));
    Assert.Equal(Expected(3), await List(Provider()));
    Assert.Equal(Expected(3), await Client().PackagesAsync(7, Token));
    await Provider().ReadPackageAsync(
        new SourceQuery("CurseForge.com/7", "", "server", "win-x64"), "2.0.0", Token);

    Assert.Equal(1, ProjectReads);
  }

  [Fact]
  public async Task LoadedProjects_AreNotSharedAcrossApiKeys() {
    await List(Provider("one"));
    await List(Provider("two"));
    await Client("three").PackagesAsync(7, Token);
    Assert.Equal(3, ProjectReads);

    await Assert.ThrowsAsync<LipException>(() => List(Provider("")));
    await Assert.ThrowsAsync<LipException>(() => Client("").PackagesAsync(7, Token));
  }

  [Fact]
  public async Task Failures_AreNotKept() {
    CliSourceProvider provider = Provider();
    _failures["project"] = HttpStatusCode.InternalServerError;
    Assert.Equal(ErrorCodes.PkgDownloadFailed,
        (await Assert.ThrowsAsync<LipException>(() => List(provider))).Code);
    Assert.Equal(CliErrorCodes.PkgIndexUnavailable,
        (await Assert.ThrowsAsync<LipException>(() => Client().PackagesAsync(7, Token))).Code);

    _failures.Clear();
    Assert.Equal(Expected(3), await List(provider));
  }

  [Fact]
  public async Task ASharedFailure_HasTheCodeOfEachCaller() {
    _failures["project"] = HttpStatusCode.InternalServerError;
    TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    _before = (_, ct) => release.Task.WaitAsync(ct);

    Task first = List(Provider());
    Task second = Client().PackagesAsync(7, Token);
    release.SetResult();

    Assert.Equal(ErrorCodes.PkgDownloadFailed,
        (await Assert.ThrowsAsync<LipException>(() => first)).Code);
    Assert.Equal(CliErrorCodes.PkgIndexUnavailable,
        (await Assert.ThrowsAsync<LipException>(() => second)).Code);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task CancellingOneCaller_DoesNotFailAnother(bool sameProvider) {
    // REQ-WKS-008
    TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    _before = (_, ct) => {
      started.TrySetResult();
      return release.Task.WaitAsync(ct);
    };
    CliSourceProvider provider = Provider();
    using CancellationTokenSource cancel = new();

    Task<IReadOnlyList<string>> cancelled = List(provider, cancel.Token);
    await started.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
    Task<IReadOnlyList<string>> kept = List(sameProvider ? provider : Provider());
    await cancel.CancelAsync();

    Exception ex = await Assert.ThrowsAnyAsync<Exception>(
        () => cancelled.WaitAsync(TimeSpan.FromSeconds(10), Token));
    Assert.True(ex is OperationCanceledException
        || ex is LipException { Code: ErrorCodes.PkgTaskCancelled }, ex.ToString());
    release.SetResult();

    Assert.Equal(Expected(3), await kept);
    Assert.Equal(1, ProjectReads);
  }

  [Fact]
  public async Task KeptProjects_ExpireAndAreBounded() {
    int loads = 0;
    Task<string> Load(CancellationToken _) => Task.FromResult($"{++loads}");
    using HttpClientHandler transport = new();

    CurseForgeCache<string> brief = new(TimeSpan.Zero, 8);
    Assert.Equal("1", await brief.GetAsync(transport, "k", "1", Load, Token));
    Assert.Equal("2", await brief.GetAsync(transport, "k", "1", Load, Token));

    CurseForgeCache<string> small = new(TimeSpan.FromHours(1), 2);
    Assert.Equal("3", await small.GetAsync(transport, "k", "1", Load, Token));
    Assert.Equal("4", await small.GetAsync(transport, "k", "2", Load, Token));
    Assert.Equal("5", await small.GetAsync(transport, "k", "3", Load, Token));
    Assert.Equal("5", await small.GetAsync(transport, "k", "3", Load, Token));
    Assert.Equal("6", await small.GetAsync(transport, "k", "1", Load, Token));
  }

  [Fact]
  public async Task CancellingTheOnlyCaller_StopsTheRequests() {
    TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    _before = async (_, ct) => {
      started.TrySetResult();
      try {
        await Task.Delay(Timeout.Infinite, ct);
      }
      finally {
        stopped.TrySetResult();
      }
    };
    using CancellationTokenSource cancel = new();
    Task loading = Client().PackagesAsync(7, cancel.Token);
    await started.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

    await cancel.CancelAsync();

    Assert.Equal(ErrorCodes.PkgTaskCancelled,
        (await Assert.ThrowsAsync<LipException>(() => loading)).Code);
    await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

    _before = (_, _) => Task.CompletedTask;
    Assert.Equal(Expected(3), await Client().PackagesAsync(7, Token));
  }
}
