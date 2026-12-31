using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Lip.Sdk.Engine;
using SdkEngine = Lip.Sdk.Engine.Engine;

namespace Lip.Sdk.Tests.Engine;

/// A package of tests/sdk/conformance/engine/concurrency.json (tests/sdk/conformance/README.md,
/// "Fixture Formats").
internal sealed record ConcurrentPackage(
    string Name,
    string Version = "1.0.0",
    IReadOnlyList<string>? Deps = null,
    string? Asset = null,
    string? Dest = null,
    bool Missing = false,
    bool BadPlace = false,
    string? Hook = null,
    string? Range = null,
    string? ExtraAsset = null) {
  public static string IdOf(string name) => $"provided.example/{name}";

  public string Id => IdOf(Name);

  public string AssetName => Asset ?? Name;

  public string File => Dest ?? $"pkgs/{Name}/data";

  public FixturePackage Fixture() {
    string url = $"{ConformanceEngine.AssetsUrl}{AssetName}.zip";
    string src = BadPlace ? "absent" : "data";
    JsonArray assets = [new JsonObject {
      ["type"] = "zip",
      ["urls"] = new JsonArray(url),
      ["place"] = new JsonArray(new JsonObject { ["src"] = src, ["dest"] = File }),
    }];
    string toml = "[[variants.\"\".assets]]\ntype = \"zip\"\n"
        + $"urls = [\"{url}\"]\nplace = [{{ src = \"{src}\", dest = \"{File}\" }}]\n";
    if (ExtraAsset is not null) {
      string extra = $"{ConformanceEngine.AssetsUrl}{AssetName}-extra.zip";
      assets.Add(new JsonObject { ["type"] = ExtraAsset, ["urls"] = new JsonArray(extra) });
      toml += $"[[variants.\"\".assets]]\ntype = \"{ExtraAsset}\"\nurls = [\"{extra}\"]\n";
    }

    return new FixturePackage(
        Id, Version, "",
        [.. (Deps ?? []).Select(d => KeyValuePair.Create(IdOf(d), Range ?? "*"))],
        Hook: Hook, Dest: File, OnlyAssets: assets, AssetsToml: toml);
  }
}

internal sealed record ConcurrentCall(string Op, IReadOnlyList<string> Requests, bool Cancel = false) {
  public override string ToString() => $"{Op} {string.Join(' ', Requests)}";
}

/// A workspace whose packages come from a thread-safe source provider and whose assets a
/// transport serves that can hold, delay or fail them.
internal sealed class ConcurrentWorkspace : IDisposable {
  public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

  private readonly List<ConcurrentPackage> _packages;
  private readonly ConcurrentDictionary<string, TaskCompletionSource> _arrived = new();
  private readonly ConcurrentDictionary<string, TaskCompletionSource> _answered = new();
  private readonly TaskCompletionSource _reached = Signal();
  private readonly TaskCompletionSource _gate = Signal();
  private HashSet<string> _barrier = [];
  private HashSet<string> _delay = [];
  private HashSet<string> _awaited = [];
  private bool _holdAfterBarrier;

  public ConcurrentWorkspace(
      IEnumerable<ConcurrentPackage> available,
      IEnumerable<ConcurrentPackage>? installed = null,
      string? cacheDir = null) {
    List<ConcurrentPackage> before = [.. installed ?? []];
    List<ConcurrentPackage> offered = [.. available];
    _packages = [.. offered, .. before];
    Ws = new ConformanceEngine(
        available: [.. offered.Select(p => p.Fixture())], serveBuilds: true, cacheDir: cacheDir);
    Ws.WriteState(before.Select(p => Ws.Install(p.Fixture(), true, "provided")));
    Ws.RunHook = command => Hook?.Invoke(command) ?? Task.FromResult(command == "fail" ? 1 : 0);
    Ws.Serve = Serve;
  }

  public ConformanceEngine Ws { get; }

  public Func<string, Task<int>>? Hook { get; set; }

  public Func<string, HttpResponseMessage?>? Override { get; set; }

  public Task Reached => _reached.Task;

  public bool BarrierTimedOut { get; private set; }

  public static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

  public SdkEngine Open(bool concurrent = true) =>
      Ws.Open(new EngineOptions("server", ConformanceEngine.Platform, Concurrent: concurrent));

  public void Dispose() {
    _gate.TrySetResult();
    Ws.Dispose();
  }

  /// Holds the requests for these assets until all have arrived; with hold, until Release.
  public void Barrier(IEnumerable<string> assets, bool hold = false) {
    _barrier = [.. assets];
    _holdAfterBarrier = hold;
  }

  public void Release() => _gate.TrySetResult();

  public void Delay(IEnumerable<string> delayed, IEnumerable<string> awaited) {
    _delay = [.. delayed];
    _awaited = [.. awaited.Where(a => !_delay.Contains(a))];
  }

  public Task Arrived(string asset) => Of(_arrived, asset).Task;

  public int RequestsFor(string asset) =>
      Ws.Requests.Count(r => r == $"{ConformanceEngine.AssetsUrl}{asset}.zip");

  public static HttpResponseMessage Answer(byte[]? body, HttpStatusCode? status = null) =>
      new(status ?? (body is null ? HttpStatusCode.NotFound : HttpStatusCode.OK)) {
        Content = new ByteArrayContent(body ?? []),
      };

  private static TaskCompletionSource Of(
      ConcurrentDictionary<string, TaskCompletionSource> signals, string asset) =>
      signals.GetOrAdd(asset, _ => Signal());

  private async Task<HttpResponseMessage?> Serve(
      HttpRequestMessage request, CancellationToken cancellationToken) {
    string url = request.RequestUri!.AbsoluteUri;
    if (!url.StartsWith(ConformanceEngine.AssetsUrl, StringComparison.Ordinal)) {
      return null;
    }

    string asset = url[ConformanceEngine.AssetsUrl.Length..^".zip".Length];
    Of(_arrived, asset).TrySetResult();
    if (_barrier.Contains(asset)) {
      if (_barrier.All(a => Of(_arrived, a).Task.IsCompleted)) {
        _reached.TrySetResult();
      }

      try {
        await _reached.Task.WaitAsync(Patience, cancellationToken);
      }
      catch (TimeoutException) {
        BarrierTimedOut = true;
        _reached.TrySetResult();
      }

      if (_holdAfterBarrier) {
        await _gate.Task.WaitAsync(Patience, cancellationToken);
      }
    }

    if (_delay.Contains(asset)) {
      try {
        await Task.WhenAll(_awaited.Select(a => Of(_answered, a).Task))
            .WaitAsync(Patience, cancellationToken);
      }
      catch (TimeoutException) {
        BarrierTimedOut = true;
      }
    }

    HttpResponseMessage response = Override?.Invoke(asset)
        ?? Answer(_packages.Any(p => p.AssetName == asset && p.Missing)
            ? null
            : ConformanceEngine.AssetZip);
    Of(_answered, asset).TrySetResult();
    return response;
  }

  public Task Run(SdkEngine engine, ConcurrentCall call, CancellationToken cancellationToken) {
    string[] requests = [.. call.Requests.Select(ConcurrentPackage.IdOf)];
    OperationOptions options = new();
    return call.Op switch {
      "install" => engine.InstallAsync(requests, options, cancellationToken),
      "update" => engine.UpdateAsync(requests, options, cancellationToken),
      "uninstall" => engine.UninstallAsync(requests, options, cancellationToken),
      "setup" => engine.SetupAsync(
          new SetupRequest(Ws.GameBuild, Ws.BuildHint, Loader: false, null, requests), options,
          cancellationToken),
      "adopt" => engine.AdoptAsync(cancellationToken),
      "recover" => engine.RecoverAsync(cancellationToken),
      "releaseLocalOwner" => engine.ReleaseLocalOwnerAsync("unowned/", cancellationToken),
      _ => throw new InvalidOperationException($"Unknown operation '{call.Op}'."),
    };
  }

  public async Task<string> Outcome(
      SdkEngine engine, ConcurrentCall call, CancellationToken cancellationToken) {
    try {
      await Run(engine, call, cancellationToken);
      return "ok";
    }
    catch (LipException ex) {
      Errors.Enqueue(ex.ToString());
      return ex.Code;
    }
  }

  public ConcurrentQueue<string> Errors { get; } = new();

  public string Explain => string.Join("\n", Errors) + "\n" + string.Join("\n", Ws.Messages);

  public List<string> Installed() => [
    .. Ws.ReadState()["packages"]!.AsArray()
        .Select(p => $"{ConformanceEngine.IdentityOf(p!)["provided.example/".Length..]}"
            + $"@{(string)p!["manifest"]!["version"]!}")
        .Order(StringComparer.Ordinal),
  ];

  /// Every file of the workspace but the lock, with its content.
  public SortedDictionary<string, string> Snapshot() {
    SortedDictionary<string, string> files = new(StringComparer.Ordinal);
    foreach (string entry in Directory.EnumerateFileSystemEntries(
        Ws.Workspace, "*", SearchOption.AllDirectories)) {
      string relative = Path.GetRelativePath(Ws.Workspace, entry).Replace('\\', '/');
      if (relative == ".lip/lock") {
        continue;
      }

      files[relative] = Directory.Exists(entry) ? "/" : Convert.ToHexString(File.ReadAllBytes(entry));
    }

    return files;
  }

  /// Holds the workspace lock as another process would.
  public FileStream HoldLock() {
    Directory.CreateDirectory(Ws.PathOf(".lip"));
    return new FileStream(
        Ws.PathOf(".lip/lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
  }

  public void AssertConsistent() {
    HashSet<string> expected = new(StringComparer.Ordinal);
    foreach (JsonNode? record in Ws.ReadState()["packages"]!.AsArray()) {
      string id = ConformanceEngine.IdentityOf(record!);
      string version = (string)record!["manifest"]!["version"]!;
      string file = _packages.First(p => p.Id == id && p.Version == version).File;
      Assert.Contains(file, record["files"]!.AsArray().Select(f => (string)f!));
      Assert.True(File.Exists(Ws.PathOf(file)), $"{file} of {id} is missing.");
      expected.Add(file);
    }

    string pkgs = Ws.PathOf("pkgs");
    if (Directory.Exists(pkgs)) {
      foreach (string file in Directory.EnumerateFiles(pkgs, "*", SearchOption.AllDirectories)) {
        string relative = Path.GetRelativePath(Ws.Workspace, file).Replace('\\', '/');
        Assert.True(expected.Contains(relative), $"{relative} belongs to no installed package.");
      }
    }

    Assert.False(File.Exists(Ws.PathOf(".lip/journal")), "A journal is left.");
  }
}
