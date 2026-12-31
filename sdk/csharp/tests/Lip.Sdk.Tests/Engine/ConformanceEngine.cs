using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using GameVersion = Lip.Sdk.Versions.GameVersion;

namespace Lip.Sdk.Tests.Engine;

/// A package of tests/sdk/conformance/engine/uninstall.json (tests/sdk/conformance/README.md,
/// "Fixture Formats").
internal sealed record FixturePackage(
    string Id,
    string Version,
    string Variant = "",
    IReadOnlyList<KeyValuePair<string, string>>? Deps = null,
    IReadOnlyList<string>? Assets = null,
    string? Hook = null,
    string? Dest = null,
    JsonArray? OnlyAssets = null,
    string? AssetsToml = null) {
  public string Name => Id[(Id.LastIndexOf('/') + 1)..];

  public string Identity => Variant == "" ? Id : $"{Id}#{Variant}";

  public string File => Dest ?? $"pkgs/{Name}/data";

  public JsonObject Manifest(string side) {
    JsonArray assets = OnlyAssets?.DeepClone().AsArray()
        ?? [new JsonObject { ["type"] = "self", ["place"] = Place(File) }];
    foreach (string type in Assets ?? []) {
      JsonObject asset = new() {
        ["type"] = type,
        ["urls"] = new JsonArray($"{ConformanceEngine.AssetsUrl}{Name}-{type}.zip"),
      };
      if (type == "zip") {
        asset["place"] = Place($"pkgs/{Name}/zip");
      }

      assets.Add(asset);
    }

    JsonObject entry = new() {
      ["side"] = side,
      ["platform"] = ConformanceEngine.Platform,
    };
    if (Deps is { Count: > 0 }) {
      JsonObject deps = [];
      foreach ((string key, string range) in Deps) {
        deps[key] = range;
      }

      entry["deps"] = deps;
    }

    entry["assets"] = assets;
    if (Hook is not null) {
      entry["hooks"] = new JsonObject { ["post_install"] = new JsonArray(Hook) };
    }

    return new JsonObject {
      ["format"] = 4,
      ["id"] = Id,
      ["version"] = Version,
      ["variants"] = new JsonObject { [Variant] = new JsonArray(entry) },
    };
  }

  public byte[] Toml(string side) {
    string entry = $"variants.\"{Variant}\"";
    StringBuilder toml = new();
    toml.Append($"format = 4\nid = \"{Id}\"\nversion = \"{Version}\"\n");
    toml.Append($"[[{entry}]]\nside = \"{side}\"\nplatform = \"{ConformanceEngine.Platform}\"\n");
    if (Deps is { Count: > 0 }) {
      toml.Append("deps = { ")
          .Append(string.Join(", ", Deps.Select(d => $"\"{d.Key}\" = \"{d.Value}\"")))
          .Append(" }\n");
    }

    if (Hook is not null) {
      toml.Append($"hooks = {{ post_install = [\"{Hook}\"] }}\n");
    }

    if (AssetsToml is not null) {
      toml.Append(AssetsToml);
    } else {
      toml.Append($"[[{entry}.assets]]\ntype = \"self\"\n")
          .Append($"place = [{{ src = \"data\", dest = \"{File}\" }}]\n");
    }
    foreach (string type in Assets ?? []) {
      toml.Append($"[[{entry}.assets]]\ntype = \"{type}\"\n")
          .Append($"urls = [\"{ConformanceEngine.AssetsUrl}{Name}-{type}.zip\"]\n");
      if (type == "zip") {
        toml.Append($"place = [{{ src = \"data\", dest = \"pkgs/{Name}/zip\" }}]\n");
      }
    }

    return Encoding.UTF8.GetBytes(toml.ToString());
  }

  private static JsonArray Place(string dest) =>
      [new JsonObject { ["src"] = "data", ["dest"] = dest }];
}

/// A prepared workspace on the real file system, operated through the public engine API, with
/// the host and the transport that tests/sdk/conformance/README.md describes for
/// engine/uninstall.json. Every network request and host call is recorded.
internal sealed class ConformanceEngine
    : IDisposable, IEnvironment, IGameProvider, ICommandRunner, IReporter, IConfirmer,
    IAssetHandler, ISourceProvider {
  public const string Platform = "win-x64";
  public const string AssetsUrl = "https://assets.example/";
  public const string BuildsUrl = "https://levimc.org/api/v5/mc/bds/versions/index.json";

  private static readonly byte[] s_data = "data"u8.ToArray();
  private static readonly byte[] s_assetZip = Zip(("data", s_data));

  private readonly string _base =
      Path.Join(Path.GetTempPath(), "lip-conformance-" + Guid.NewGuid().ToString("N"));
  private readonly IReadOnlyList<FixturePackage> _available;
  private readonly GameVersion? _game;
  private readonly string? _cacheDir;
  private int _planInstallCalls;
  private int _gameCalls;
  private int _packageReads;

  public ConformanceEngine(
      string side = "server",
      string? game = "1.26.60.6",
      bool legacyRoleVariants = false,
      IReadOnlyList<FixturePackage>? available = null,
      bool serveBuilds = false,
      string? cacheDir = null)
      : this(side, game, game, legacyRoleVariants, available, serveBuilds, cacheDir) {
  }

  /// A workspace whose state file records game and whose host reports reportedGame.
  public ConformanceEngine(
      string side,
      string? game,
      string? reportedGame,
      bool legacyRoleVariants,
      IReadOnlyList<FixturePackage>? available,
      bool serveBuilds,
      string? cacheDir = null) {
    _cacheDir = cacheDir;
    Side = side;
    _available = available ?? [];
    GameBuild = game;
    BuildHint = side == "server" ? "windows" : "";
    if (reportedGame is not null) {
      _game = Lip.Sdk.Versions.Versions.ParseGame(reportedGame)! with { BuildHint = BuildHint };
    }

    Workspace = Directory.CreateDirectory(Path.Join(_base, "ws")).FullName;
    Transport = new RecordingTransport(this, serveBuilds);
    Engine = Open(new EngineOptions(side, Platform, LegacyRoleVariants: legacyRoleVariants));
  }

  /// Another engine on the same workspace, with the same host, cache and transport.
  public Lip.Sdk.Engine.Engine Open(EngineOptions options) => EngineFactory.Open(
      Workspace, options, new HostServices(this, this, this, this, this, this, this));

  /// Answers requests in place of the transport, when set and when it returns a response.
  public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage?>>? Serve {
    get; set;
  }

  /// What the source provider gives for a package, when set.
  public Func<FixturePackage, ProvidedPackage>? Provide { get; set; }

  public Func<string, ProvidedPackage?>? ProvideLocal { get; set; }

  /// Runs before the source provider answers a query.
  public Func<string, Task>? BeforeQuery { get; set; }

  public Func<AssetPlanRequest, Task<AssetPlanResult>>? PlanAsset { get; set; }

  public Func<string, Task<int>>? RunHook { get; set; }

  public bool AcceptGame { get; set; }

  /// The calls of the confirmer, the asset handler and IGameProvider.InstallAsync, by name.
  public ConcurrentQueue<string> HostCalls { get; } = new();

  public ConcurrentQueue<Progress> ProgressRecords { get; } = new();

  public string Side { get; }

  public string? GameBuild { get; }

  public string BuildHint { get; }

  public string Workspace { get; }

  public Lip.Sdk.Engine.Engine Engine { get; }

  public ConcurrentQueue<string> Requests { get; } = new();

  public ConcurrentQueue<string> Queried { get; } = new();

  public ConcurrentQueue<string> Messages { get; } = new();

  public int AssetRequests => Requests.Count(r => r.StartsWith(AssetsUrl, StringComparison.Ordinal));

  public int PlanInstallCalls => _planInstallCalls;

  public int PackageReads => _packageReads;

  /// The calls of ConfirmGameAsync and IGameProvider.InstallAsync.
  public int GameCalls => _gameCalls;

  public string StatePath => PathOf(".lip/state.json");

  public void Dispose() {
    Transport.Dispose();
    if (Directory.Exists(_base)) {
      Directory.Delete(_base, recursive: true);
    }
  }

  public string PathOf(string relative) => Path.Join([Workspace, .. relative.Split('/')]);

  public void WriteFile(string relative, string content) =>
      WriteFile(relative, Encoding.UTF8.GetBytes(content));

  public void WriteFile(string relative, byte[] content) {
    string path = PathOf(relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllBytes(path, content);
  }

  /// Writes the file of an installed package and returns its record in the state file.
  public JsonObject Install(
      FixturePackage package, bool isExplicit, string source, string? commit = null,
      string? reference = null) {
    WriteFile(package.File, s_data);
    JsonObject record = new() {
      ["manifest"] = package.Manifest(Side),
      ["variant"] = package.Variant,
      ["explicit"] = isExplicit,
      ["ref"] = source switch {
        "git" => reference ?? package.Identity,
        "provided" => reference ?? package.Identity,
        "url" => $"https://files.example/{package.Name}.zip"
            + (package.Variant == "" ? "" : $"#{package.Variant}"),
        "local" => LocalSource(package),
        "store" => StoredSource(package),
        _ => throw new InvalidOperationException($"Unknown source '{source}'."),
      },
    };
    if (source == "git") {
      record["commit"] = commit;
    }

    record["files"] = new JsonArray(package.File);
    return record;
  }

  public void WriteState(IEnumerable<JsonObject> packages) {
    JsonObject state = new() {
      ["format"] = 4,
      ["side"] = Side,
      ["platform"] = Platform,
    };
    if (GameBuild is not null) {
      state["game"] = new JsonObject { ["build"] = GameBuild, ["build_hint"] = BuildHint };
    }

    state["packages"] = new JsonArray([.. packages]);
    WriteFile(".lip/state.json", state.ToJsonString());
  }

  public JsonObject ReadState() => JsonNode.Parse(File.ReadAllText(StatePath))!.AsObject();

  public static string IdentityOf(JsonNode record) {
    string id = (string)record["manifest"]!["id"]!;
    string variant = (string)record["variant"]!;
    return variant == "" ? id : $"{id}#{variant}";
  }

  private string LocalSource(FixturePackage package) {
    string directory = Directory.CreateDirectory(Path.Join(_base, "local", package.Name)).FullName;
    File.WriteAllBytes(Path.Join(directory, "lip.toml"), package.Toml(Side));
    File.WriteAllBytes(Path.Join(directory, "data"), s_data);
    return FileUri(directory, package.Variant);
  }

  private string StoredSource(FixturePackage package) {
    byte[] zip = Zip(("lip.toml", package.Toml(Side)), ("data", s_data));
    string relative = $".lip/local/{Convert.ToHexStringLower(SHA256.HashData(zip))}";
    WriteFile(relative, zip);
    return FileUri(PathOf(relative), package.Variant);
  }

  private static string FileUri(string path, string variant) =>
      new Uri(path).AbsoluteUri + (variant == "" ? "" : $"#{variant}");

  public static byte[] AssetZip => s_assetZip;

  public static byte[] Zip(params (string Name, byte[] Content)[] entries) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach ((string name, byte[] content) in entries) {
        using Stream entry = zip.CreateEntry(name).Open();
        entry.Write(content);
      }
    }

    return stream.ToArray();
  }

  public string AppName => "lip";
  public string UserAgent => "lip";
  string IEnvironment.Platform => Platform;
  public string ConfigDir => Path.Join(_base, "config");
  public string CacheDir => _cacheDir ?? Path.Join(_base, "cache");
  public string DataDir => Path.Join(_base, "data");
  public string StateDir => Path.Join(_base, "state");
  public string TimeZone => "";
  public IReadOnlyList<string> Locales => [];
  public HttpMessageHandler Transport { get; }
  public Uri? ProxyFor(Uri url) => null;
  public string? GetEnv(string name) => null;

  public Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken) =>
      Task.FromResult(_game);

  public Task InstallAsync(
      string workspace, GameVersion version, string build, IReporter progress,
      CancellationToken cancellationToken) {
    Interlocked.Increment(ref _gameCalls);
    HostCalls.Enqueue("GameProvider.install");
    return Task.CompletedTask;
  }

  public Task<int> RunAsync(
      string directory, string command, IReadOnlyDictionary<string, string> env,
      IReporter output, CancellationToken cancellationToken) =>
      RunHook?.Invoke(command) ?? Task.FromResult(0);

  public void Info(string message) => Messages.Enqueue(message);
  public void Success(string message) => Messages.Enqueue(message);
  public void Warning(string message) => Messages.Enqueue(message);
  public void Error(string message) => Messages.Enqueue(message);
  public void Progress(Progress record) => ProgressRecords.Enqueue(record);

  public Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken) {
    HostCalls.Enqueue("Confirmer.confirmHooks");
    return Task.FromResult(true);
  }

  public Task<bool> ConfirmGameAsync(
      GameVersion? current, GameVersion wanted, CancellationToken cancellationToken) {
    Interlocked.Increment(ref _gameCalls);
    HostCalls.Enqueue("Confirmer.confirmGame");
    return Task.FromResult(AcceptGame);
  }

  public bool Handles(string assetType) {
    HostCalls.Enqueue("AssetHandler.handles");
    return assetType == "mcpack";
  }

  public Task<AssetPlanResult> PlanInstallAsync(
      AssetPlanRequest request, CancellationToken cancellationToken) {
    Interlocked.Increment(ref _planInstallCalls);
    HostCalls.Enqueue("AssetHandler.planInstall");
    return PlanAsset?.Invoke(request) ?? Task.FromResult(new AssetPlanResult([]));
  }

  public Task<IReadOnlyList<FileWrite>> FinalizeAssetsAsync(
      AssetFinalizeRequest request, CancellationToken cancellationToken) {
    HostCalls.Enqueue("AssetHandler.finalize");
    return Task.FromResult<IReadOnlyList<FileWrite>>([]);
  }

  public Task<IReadOnlyList<AdoptedContent>> ScanUnownedAsync(
      UnownedScanRequest request, CancellationToken cancellationToken) {
    HostCalls.Enqueue("AssetHandler.scanUnowned");
    return Task.FromResult<IReadOnlyList<AdoptedContent>>([]);
  }

  public bool HandlesLocation(string location) =>
      location.StartsWith("provided.example/", StringComparison.Ordinal);

  public async Task<IReadOnlyList<ProvidedVersion>> ListVersionsAsync(
      SourceQuery query, CancellationToken cancellationToken) {
    Queried.Enqueue(query.Location);
    if (BeforeQuery is not null) {
      await BeforeQuery(query.Location);
    }

    return [
      .. _available.Where(p => p.Id == query.Location).Select(p => new ProvidedVersion(p.Version)),
    ];
  }

  public async Task<ProvidedPackage> ReadPackageAsync(
      SourceQuery query, string version, CancellationToken cancellationToken) {
    Queried.Enqueue(query.Location);
    if (BeforeQuery is not null) {
      await BeforeQuery(query.Location);
    }

    Interlocked.Increment(ref _packageReads);
    FixturePackage package = _available.FirstOrDefault(
        p => p.Id == query.Location && p.Version == version)
        ?? throw new LipException(
            ErrorCodes.PkgVersionNotFound, $"{query.Location}@{version} is not available.");
    return Provide?.Invoke(package) ?? new ProvidedPackage(package.Toml(Side), new DataArchive());
  }

  public Task<ProvidedPackage?> ReadLocalAsync(
      string path, string side, string platform, CancellationToken cancellationToken) =>
      Task.FromResult(ProvideLocal?.Invoke(path));

  private sealed class DataArchive : IArchiveReader {
    public IReadOnlyList<string> Files() => ["data"];

    public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) =>
        Task.FromResult(s_data);

    public void Dispose() { }
  }

  private sealed class RecordingTransport(ConformanceEngine owner, bool serveBuilds)
      : HttpMessageHandler {
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) {
      string url = request.RequestUri!.AbsoluteUri;
      owner.Requests.Enqueue(url);
      if (owner.Serve is not null && await owner.Serve(request, cancellationToken) is { } served) {
        served.RequestMessage = request;
        return served;
      }

      byte[]? body = url.StartsWith(AssetsUrl, StringComparison.Ordinal) ? s_assetZip
          : serveBuilds && url == BuildsUrl
              ? File.ReadAllBytes(Conformance.PathOf("server", "bds-versions.json"))
              : null;
      return new HttpResponseMessage(body is null ? HttpStatusCode.NotFound : HttpStatusCode.OK) {
        RequestMessage = request,
        Content = new ByteArrayContent(body ?? []),
      };
    }
  }
}
