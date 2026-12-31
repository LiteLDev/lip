using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PackageFile;
using Moq;
using GameVersion = Lip.Sdk.Versions.GameVersion;
using OperationOptions = Lip.Sdk.Engine.OperationOptions;

namespace Lip.Sdk.Tests.Engine;

/// Core SDK engine boundary tests (protocol/lip-sdk.3.scd): EngineFactory.Open, Unattended,
/// IAssetHandler (two-phase transaction, ERR_PKG_UNSUPPORTED_ASSET, FinalizeAssetsAsync rollback,
/// ScanUnownedAsync), ISourceProvider (remote without commit, Engine.ReadLocalAsync / StoreAsync),
/// Engine.ReleaseLocalOwnerAsync, EngineOptions.ProtectedDirs, and state.json asset_data +
/// legacy worlds normalization.
public sealed class EngineFactoryTests : IDisposable {
  private readonly string _root =
      Path.Join(Path.GetTempPath(), "lip-engine-" + Guid.NewGuid().ToString("N"));
  private readonly string _incoming;

  public EngineFactoryTests() {
    _incoming = _root + "-incoming";
    Directory.CreateDirectory(_root);
    Directory.CreateDirectory(_incoming);
  }

  public void Dispose() {
    foreach (string directory in (string[])[_root, _incoming]) {
      if (Directory.Exists(directory)) {
        Directory.Delete(directory, recursive: true);
      }
    }
  }

  private static readonly GameVersion Game = new("1.21.130.4", "1.21.130", "1.21.130-patch.4", "");

  private static HostServices Host(
      IAssetHandler? assetHandler = null,
      ISourceProvider? sourceProvider = null) => new(
      TestEnvironment.Instance,
      GameProvider: new InstalledGame(),
      CommandRunner: Mock.Of<ICommandRunner>(),
      AssetHandler: assetHandler,
      SourceProvider: sourceProvider);

  internal sealed class InstalledGame : IGameProvider {
    public Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken) =>
        Task.FromResult<GameVersion?>(Game);

    public Task InstallAsync(
        string workspace, GameVersion version, string build, IReporter progress,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The tests install no game.");
  }

  private static byte[] MakeZip(Dictionary<string, string> entries) {
    using MemoryStream ms = new();
    using (ZipArchive zip = new(ms, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach ((string name, string content) in entries) {
        using Stream s = zip.CreateEntry(name).Open();
        s.Write(Encoding.UTF8.GetBytes(content));
      }
    }

    return ms.ToArray();
  }

  private static byte[] MakeZipBytes(Dictionary<string, byte[]> entries) {
    using MemoryStream ms = new();
    using (ZipArchive zip = new(ms, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach ((string name, byte[] content) in entries) {
        using Stream s = zip.CreateEntry(name).Open();
        s.Write(content);
      }
    }

    return ms.ToArray();
  }

  [Fact]
  public void Open_SideNeitherServerNorClient_ThrowsInvalidArgument() {
    LipException ex = Assert.Throws<LipException>(
        () => EngineFactory.Open(_root, new EngineOptions("desktop", "win-x64"), Host()));
    Assert.Equal(ErrorCodes.PkgInvalidArgument, ex.Code);
  }

  [Fact]
  public void Open_GithubProxyNotAUrl_ThrowsInvalidGithubProxy() {
    LipException ex = Assert.Throws<LipException>(() => EngineFactory.Open(
        _root, EngineOptions.Server with { GithubProxy = "not a url" }, Host()));
    Assert.Equal(ErrorCodes.PkgInvalidGithubProxy, ex.Code);
  }

  [Fact]
  public async Task Unattended_LetsHooksRun_AndNeverTheGame() {
    Unattended confirmer = new();
    GameVersion game = new("1.21.130.4", "1.21.130", "1.21.130-patch.4", "windows");

    Assert.True(await confirmer.ConfirmHooksAsync([], TestContext.Current.CancellationToken));
    Assert.False(await confirmer.ConfirmGameAsync(
        null, game, TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task Install_NonBuiltInAssetWithoutHandler_FailsEarlyWithUnsupportedAsset() {
    string pkgZip = Path.Join(_incoming, "modpkg.zip");
    File.WriteAllBytes(pkgZip, MakeZipBytes(new() {
      ["lip.toml"] = Encoding.UTF8.GetBytes("""
          format = 4
          id = "example.com/modpkg"
          version = "1.0.0"
          [[variants.""]]
          side = "server"
          platform = "win-x64"
          [[variants."".assets]]
          type = "mcmod"
          src = "inner.zip"
          """),
      ["inner.zip"] = MakeZip(new() { ["hello.txt"] = "hi" }),
    }));

    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("server", "win-x64"), Host());
    CancellationToken ct = TestContext.Current.CancellationToken;

    LipException ex = await Assert.ThrowsAsync<LipException>(
        () => engine.InstallAsync([pkgZip], new OperationOptions(), ct));
    Assert.Equal(ErrorCodes.PkgUnsupportedAsset, ex.Code);
    Assert.False(File.Exists(Path.Join(_root, ".lip", "state.json")));
  }

  // REQ-WKS-001
  [Fact]
  public async Task AssetHandler_TwoPhaseInstallFinalizeAndRollback_IsAtomicAndPersistsAssetData() {
    string pkgZip = Path.Join(_incoming, "custom.zip");
    File.WriteAllBytes(pkgZip, MakeZipBytes(new() {
      ["lip.toml"] = Encoding.UTF8.GetBytes("""
          format = 4
          id = "example.com/custom"
          version = "1.0.0"
          [[variants.""]]
          side = "server"
          platform = "win-x64"
          [[variants."".assets]]
          type = "mcpack"
          src = "pack.zip"
          """),
      ["pack.zip"] = MakeZip(new() { ["data.txt"] = "payload" }),
    }));

    RecordingAssetHandler handler = new();
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("server", "win-x64"), Host(assetHandler: handler));
    CancellationToken ct = TestContext.Current.CancellationToken;

    // 1. DryRun runs PlanInstallAsync but skips FinalizeAssetsAsync.
    await engine.InstallAsync([pkgZip], new OperationOptions(DryRun: true), ct);
    Assert.Equal(1, handler.PlanCalls);
    Assert.Equal(0, handler.FinalizeCalls);
    Assert.False(File.Exists(Path.Join(_root, "custom_out", "data.txt")));

    // REQ-WKS-001: finalization fails after placement, inside the active transaction.
    handler.FailFinalize = true;
    LipException error = await Assert.ThrowsAsync<LipException>(
        () => engine.InstallAsync([pkgZip], new OperationOptions(), ct));
    Assert.Equal(ErrorCodes.PkgOperationFailed, error.Code);
    Assert.True(handler.SawJournalAndPayload);
    Assert.False(File.Exists(Path.Join(_root, "custom_out", "data.txt")));
    Assert.False(File.Exists(Path.Join(_root, "finalized.json")));
    Assert.False(File.Exists(Path.Join(_root, ".lip", "state.json")));
    Assert.False(await engine.HasJournalAsync(ct));

    // 3. Normal install commits both planned writes and finalized journaled writes + asset_data.
    handler.FailFinalize = false;
    await engine.InstallAsync([pkgZip], new OperationOptions(), ct);
    Assert.Equal("payload", File.ReadAllText(Path.Join(_root, "custom_out", "data.txt")));
    Assert.Equal("""{"activated":true}""", File.ReadAllText(Path.Join(_root, "finalized.json")));

    StateFile? state = Lip.Sdk.PackageFile.PackageFile.ReadState(_root);
    Assert.NotNull(state);
    StatePackage pkg = Assert.Single(state.Packages);
    Assert.NotNull(pkg.AssetData);
    Assert.True(pkg.AssetData.TryGetValue("mcpack", out JsonElement packState));
    Assert.Equal("ok", packState.GetProperty("marker").GetString());

    Lip.Sdk.Engine.InstalledPackage listed =
        Assert.Single(await engine.PackagesAsync(ct), p => !VirtualGame.Is(p.Id));
    Assert.NotNull(listed.AssetData);
    Assert.Equal("ok", listed.AssetData["mcpack"].GetProperty("marker").GetString());

    // 4. Raw state.json never emits legacy top-level "worlds".
    string rawState = File.ReadAllText(Path.Join(_root, ".lip", "state.json"));
    Assert.Contains("\"asset_data\"", rawState, StringComparison.Ordinal);
    Assert.DoesNotContain("\"worlds\"", rawState, StringComparison.Ordinal);
  }

  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  private static extern bool CreateHardLinkW(string newPath, string existingPath, nint reserved);

  [Theory]
  [InlineData("state.json.tmp")]
  [InlineData("state.json")]
  [InlineData(null)]
  public async Task Install_PublishesStateOnlyByReplacingFromItsSibling(string? blockedPath) {
    string lip = Directory.CreateDirectory(Path.Join(_root, ".lip")).FullName;
    string state = Path.Join(lip, "state.json");
    string staged = state + ".tmp";
    const string before = """
        { "format": 4, "side": "server", "platform": "win-x64",
          "game": { "build": "1.21.130.4", "build_hint": "windows" }, "packages": [] }
        """;
    if (blockedPath != "state.json") {
      File.WriteAllText(state, before);
    }
    string target = Path.Join(_root, "data.txt");
    File.WriteAllText(target, "original");
    File.WriteAllText(Path.Join(_incoming, "data.txt"), "replacement");
    File.WriteAllText(Path.Join(_incoming, "lip.toml"), """
        format = 4
        id = "example.com/data"
        version = "1.0.0"
        [[variants.""]]
        side = "server"
        platform = "win-x64"
        [[variants."".assets]]
        type = "self"
        place = [{ src = "data.txt", dest = "data.txt" }]
        """);
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("server", "win-x64"), Host());
    CancellationToken ct = TestContext.Current.CancellationToken;

    if (blockedPath is not null) {
      // INV-WKS-001: block either staging or the final rename.
      Directory.CreateDirectory(Path.Join(lip, blockedPath));
      Exception? error = await Record.ExceptionAsync(
          () => engine.InstallAsync([_incoming], new OperationOptions(), ct));

      // REQ-WKS-001, REQ-SDK-001: a workspace write failure must undo the replacement.
      Assert.Equal("original", File.ReadAllText(target));
      if (blockedPath == "state.json") {
        Assert.True(Directory.Exists(state));
        Assert.False(File.Exists(staged));
      } else {
        Assert.Equal(before, File.ReadAllText(state));
      }
      Assert.False(await engine.HasJournalAsync(ct));
      Assert.Equal(ErrorCodes.PkgOperationFailed, Assert.IsAssignableFrom<LipException>(error).Code);
      return;
    }

    // INV-WKS-001: pin the old file so an in-place write is observable. On Windows
    // an open handle can prevent replacement even when it shares delete access.
    if (OperatingSystem.IsWindows()) {
      string snapshot = Path.Join(_root, "old-state");
      Assert.True(CreateHardLinkW(snapshot, state, 0), Marshal.GetLastPInvokeErrorMessage());
      await engine.InstallAsync([_incoming], new OperationOptions(), ct);
      Assert.Equal(before, File.ReadAllText(snapshot));
    } else {
      using StreamReader previous = File.OpenText(state);
      await engine.InstallAsync([_incoming], new OperationOptions(), ct);
      Assert.Equal(before, await previous.ReadToEndAsync(ct));
    }
    Assert.Equal("replacement", File.ReadAllText(target));
    StateFile? current = Lip.Sdk.PackageFile.PackageFile.ReadState(_root);
    Assert.NotNull(current);
    StatePackage package = Assert.Single(current.Packages);
    Assert.Equal("example.com/data", package.Manifest.Id);
    Assert.Equal(["data.txt"], package.Files);
    Assert.False(File.Exists(staged));
    Assert.False(await engine.HasJournalAsync(ct));
  }

  [Fact]
  public async Task StateJson_LegacyWorlds_NormalizedIntoAssetDataAndNotReEmitted() {
    Directory.CreateDirectory(Path.Join(_root, ".lip"));
    string worldPkgRef = new Uri(Path.Join(_incoming, "worldpkg.zip")).AbsoluteUri;
    File.WriteAllText(Path.Join(_root, ".lip", "state.json"), $$"""
        {
          "format": 4,
          "side": "server",
          "platform": "win-x64",
          "game": { "build": "1.21.130.4", "build_hint": "windows" },
          "packages": [
            {
              "manifest": {
                "format": 4,
                "id": "example.com/worldpkg",
                "version": "1.0.0",
                "variants": { "": [ { "side": "server", "platform": "win-x64" } ] }
              },
              "variant": "",
              "explicit": true,
              "ref": "{{worldPkgRef}}",
              "files": [],
              "worlds": [ "worlds/MyWorld" ]
            }
          ]
        }
        """);

    StateFile? state = Lip.Sdk.PackageFile.PackageFile.ReadState(_root);
    Assert.NotNull(state);
    StatePackage pkg = Assert.Single(state.Packages);
    Assert.NotNull(pkg.AssetData);
    Assert.True(pkg.AssetData.TryGetValue("mcworld", out JsonElement mcworld));
    Assert.Equal(
        ["worlds/MyWorld"],
        mcworld.GetProperty("worlds").EnumerateArray().Select(e => e.GetString()));

    // Installing another package preserves the untouched package's normalized asset_data and never
    // re-emits top-level "worlds".
    string otherDir = Path.Join(_incoming, "other");
    Directory.CreateDirectory(otherDir);
    File.WriteAllText(Path.Join(otherDir, "lip.toml"), """
        format = 4
        id = "example.com/other"
        version = "1.0.0"
        [[variants.""]]
        side = "server"
        platform = "win-x64"
        [[variants."".assets]]
        type = "self"
        place = [{ src = "a.txt", dest = "a.txt" }]
        """);
    File.WriteAllText(Path.Join(otherDir, "a.txt"), "hello");

    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("server", "win-x64"), Host());
    await engine.InstallAsync([otherDir], new OperationOptions(), TestContext.Current.CancellationToken);

    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Join(_root, ".lip", "state.json")));
    JsonElement firstPkg = doc.RootElement.GetProperty("packages").EnumerateArray()
        .First(p => p.GetProperty("manifest").GetProperty("id").GetString() == "example.com/worldpkg");
    Assert.False(firstPkg.TryGetProperty("worlds", out _));
    Assert.Equal(
        "worlds/MyWorld",
        firstPkg.GetProperty("asset_data").GetProperty("mcworld").GetProperty("worlds")[0].GetString());
  }

  [Fact]
  public async Task SourceProvider_RemoteAndReadLocalAndStoreAndAdopt_WorkEndToEnd() {
    string rawLocal = Path.Join(_incoming, "mycontent.bin");
    File.WriteAllText(rawLocal, "raw-content");
    StubSourceProvider sourceProvider = new();
    RecordingAssetHandler assetHandler = new();

    // Without SourceProvider, Engine.ReadLocalAsync fails with ERR_PKG_LOCAL_NOT_A_PACKAGE.
    Lip.Sdk.Engine.Engine noProvider = EngineFactory.Open(
        _root, new EngineOptions("server", "win-x64"), Host());
    CancellationToken ct = TestContext.Current.CancellationToken;
    LipException noProvEx = await Assert.ThrowsAsync<LipException>(
        () => noProvider.ReadLocalAsync(rawLocal, ct));
    Assert.Equal(ErrorCodes.PkgLocalNotAPackage, noProvEx.Code);

    // Missing file fails with ERR_PKG_LOCAL_NOT_FOUND.
    LipException missingEx = await Assert.ThrowsAsync<LipException>(
        () => noProvider.ReadLocalAsync(Path.Join(_incoming, "does-not-exist.bin"), ct));
    Assert.Equal(ErrorCodes.PkgLocalNotFound, missingEx.Code);

    // With SourceProvider: ReadLocalAsync -> StoreAsync -> InstallAsync -> ReleaseLocalOwnerAsync.
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root,
        new EngineOptions("server", "win-x64", ProtectedDirs: ["protected_dir"]),
        Host(assetHandler: assetHandler, sourceProvider: sourceProvider));

    LocalPackage local = await engine.ReadLocalAsync(rawLocal, ct);
    Assert.Equal("example.com/localcontent", local.Id);
    Assert.Equal("1.0.0", local.Version);
    string stored = await engine.StoreAsync(local, ct);
    Assert.Equal(Path.Join(_root, ".lip", "local"), Path.GetDirectoryName(stored));

    // Remote source from SourceProvider records no commit in state.json.
    await engine.InstallAsync(["custom.host/42"], new OperationOptions(), ct);
    StateFile? state = Lip.Sdk.PackageFile.PackageFile.ReadState(_root);
    Assert.NotNull(state);
    StatePackage remotePkg = Assert.Single(state.Packages, p => p.Manifest.Id == "custom.host/42");
    Assert.Null(remotePkg.Commit);
    Assert.Equal("from-provider", File.ReadAllText(Path.Join(_root, "provider_file.txt")));

    // AdoptAsync delegates to AssetHandler.ScanUnownedAsync.
    string unownedDir = Path.Join(_root, "unowned", "item1");
    Directory.CreateDirectory(unownedDir);
    File.WriteAllText(Path.Join(unownedDir, "f.txt"), "unowned");
    assetHandler.UnownedToReturn.Add(new AdoptedContent(
        "levimc.internal/mcpack/item1",
        "1.0.0",
        "item1",
        "mcpack",
        "item1",
        Encoding.UTF8.GetBytes("""
            format = 4
            id = "levimc.internal/mcpack/item1"
            version = "1.0.0"
            [[variants.""]]
            side = "server"
            platform = "win-x64"
            [[variants."".assets]]
            type = "mcpack"
            src = "item1.mcpack"
            """),
        unownedDir,
        "item1.mcpack",
        ["unowned/item1/f.txt"]));

    IReadOnlyList<string> adopted = await engine.AdoptAsync(ct);
    Assert.Equal(["levimc.internal/mcpack/item1"], adopted);
    Assert.True(await engine.ReleaseLocalOwnerAsync("unowned/item1/", ct));
    Assert.True(File.Exists(Path.Join(unownedDir, "f.txt")));
  }

  private static AdoptedContent World(string path) => new(
      "levimc.internal/mcworld/test", "1.0.0", "test", "mcworld", "test",
      """
      format = 4
      id = "levimc.internal/mcworld/test"
      version = "1.0.0"
      [[variants.""]]
      side = "server"
      platform = "win-x64"
      [[variants."".assets]]
      type = "mcworld"
      src = "test.mcworld"
      """u8.ToArray(), path, "test.mcworld", []);

  // REQ-WKS-001: lip-workspace(7), "Adoption" and "Content packages".
  // Run with dotnet test --filter Adopt_LargeWorld -e DOTNET_GCHeapHardLimit=4000000 (64 MiB).
  [Fact]
  public async Task Adopt_LargeWorld_RecordsACompleteContentAddressedArchive() {
    CancellationToken ct = TestContext.Current.CancellationToken;
    AdoptedContent world = World(Path.Join(_root, "worlds", "test"));
    Directory.CreateDirectory(Path.Join(world.ContentPath, "db"));
    File.WriteAllText(Path.Join(world.ContentPath, "level.dat"), "level");
    string data = Path.Join(world.ContentPath, "db", "data");
    using (FileStream file = File.Create(data)) {
      // A block larger than the compression window keeps the archive large too.
      byte[] block = new byte[256 * 1024];
      new Random(42).NextBytes(block);
      for (int i = 0; i < 64; i++) {
        file.Write(block);
      }
    }

    RecordingAssetHandler handler = new();
    handler.UnownedToReturn.Add(world);
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("server", "win-x64"), Host(assetHandler: handler));
    Assert.Equal([world.Id], await engine.AdoptAsync(ct));
    Assert.Empty(await engine.AdoptAsync(ct));

    StatePackage package = Assert.Single(Lip.Sdk.PackageFile.PackageFile.ReadState(_root)!.Packages);
    Assert.True(package.Explicit);
    Assert.Empty(package.Files);
    string path = Assert.Single(Directory.GetFiles(Path.Join(_root, ".lip", "local")));
    Assert.Equal(path, new Uri(package.Ref).LocalPath);
    using FileStream stored = File.OpenRead(path);
    Assert.Equal(Path.GetFileName(path), Convert.ToHexStringLower(await SHA256.HashDataAsync(stored, ct)));
    stored.Position = 0;
    using ZipArchive outer = new(stored, ZipArchiveMode.Read);
    using Stream manifest = outer.GetEntry("lip.toml")!.Open();
    Assert.Equal(SHA256.HashData(world.Manifest), await SHA256.HashDataAsync(manifest, ct));
    using Stream content = outer.GetEntry(world.ContentFileName)!.Open();
    using FileStream copy = File.Create(Path.Join(_incoming, world.ContentFileName));
    await content.CopyToAsync(copy, ct);
    copy.Position = 0;
    using ZipArchive inner = new(copy, ZipArchiveMode.Read);
    Assert.Equal(["db/data", "level.dat"], inner.Entries.Select(entry => entry.FullName));
    using Stream archived = inner.GetEntry("db/data")!.Open();
    using FileStream original = File.OpenRead(data);
    Assert.Equal(await SHA256.HashDataAsync(original, ct), await SHA256.HashDataAsync(archived, ct));
  }

  // REQ-WKS-001: unreadable content is left alone and can be adopted on a later attempt.
  [Fact]
  public async Task Adopt_MissingContent_LeavesNoPartialArchiveOrState() {
    CancellationToken ct = TestContext.Current.CancellationToken;
    AdoptedContent world = World(Path.Join(_root, "test.mcworld"));
    RecordingAssetHandler handler = new();
    handler.UnownedToReturn.Add(world);
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("server", "win-x64"), Host(assetHandler: handler));
    Assert.Empty(await engine.AdoptAsync(ct));
    Assert.Null(Lip.Sdk.PackageFile.PackageFile.ReadState(_root));
    string local = Path.Join(_root, ".lip", "local");
    Assert.False(Directory.Exists(local) && Directory.EnumerateFiles(local).Any());

    byte[] bytes = MakeZip(new() { ["level.dat"] = "level" });
    File.WriteAllBytes(world.ContentPath, bytes);
    Assert.Equal([world.Id], await engine.AdoptAsync(ct));
    using ZipArchive zip = ZipFile.OpenRead(Assert.Single(Directory.GetFiles(local)));
    using Stream entry = zip.GetEntry(world.ContentFileName)!.Open();
    Assert.Equal(SHA256.HashData(bytes), await SHA256.HashDataAsync(entry, ct));
  }

  [Fact]
  public async Task ProtectedDirs_PreventsPurgeAndEmptyDirCleanup() {
    string pkgDir = Path.Join(_incoming, "purger");
    Directory.CreateDirectory(pkgDir);
    File.WriteAllText(Path.Join(pkgDir, "lip.toml"), """
        format = 4
        id = "example.com/purger"
        version = "1.0.0"
        [[variants.""]]
        side = "server"
        platform = "win-x64"
        purge = ["keepme/", "removeme/"]
        [[variants."".assets]]
        type = "self"
        place = [
          { src = "a.txt", dest = "keepme/sub/a.txt" },
          { src = "b.txt", dest = "removeme/b.txt" }
        ]
        """);
    File.WriteAllText(Path.Join(pkgDir, "a.txt"), "a");
    File.WriteAllText(Path.Join(pkgDir, "b.txt"), "b");

    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root,
        new EngineOptions("server", "win-x64", ProtectedDirs: ["keepme"]),
        Host());
    CancellationToken ct = TestContext.Current.CancellationToken;

    await engine.InstallAsync([pkgDir], new OperationOptions(), ct);
    await engine.UninstallAsync(["example.com/purger"], new OperationOptions(), ct);

    Assert.True(Directory.Exists(Path.Join(_root, "keepme")));
    Assert.False(Directory.Exists(Path.Join(_root, "keepme", "sub")));
    Assert.False(Directory.Exists(Path.Join(_root, "removeme")));
  }

  private sealed class RecordingAssetHandler : IAssetHandler {
    public int PlanCalls { get; private set; }
    public int FinalizeCalls { get; private set; }
    public bool FailFinalize { get; set; }
    public bool SawJournalAndPayload { get; private set; }
    public List<AdoptedContent> UnownedToReturn { get; } = [];

    public bool Handles(string assetType) => assetType == "mcpack";

    public Task<AssetPlanResult> PlanInstallAsync(
        AssetPlanRequest request, CancellationToken cancellationToken) {
      PlanCalls++;
      List<PlannedWrite> writes = [
        .. request.Archive.Files().Select(f => new PlannedWrite($"custom_out/{f}", SourceKey: f, Owned: true)),
      ];
      using JsonDocument state = JsonDocument.Parse("""{"marker":"ok"}""");
      return Task.FromResult(new AssetPlanResult(writes, state.RootElement.Clone()));
    }

    public Task<IReadOnlyList<FileWrite>> FinalizeAssetsAsync(
        AssetFinalizeRequest request, CancellationToken cancellationToken) {
      FinalizeCalls++;
      if (FailFinalize) {
        SawJournalAndPayload = File.Exists(Path.Join(request.Workspace, ".lip", "journal"))
            && File.ReadAllText(Path.Join(request.Workspace, "custom_out", "data.txt")) == "payload";
        throw new LipException(ErrorCodes.PkgOperationFailed, "Simulated finalize failure.");
      }

      if (request.Installed.Count == 0) {
        return Task.FromResult<IReadOnlyList<FileWrite>>([]);
      }

      return Task.FromResult<IReadOnlyList<FileWrite>>([
        new FileWrite("finalized.json", Encoding.UTF8.GetBytes("""{"activated":true}""")),
      ]);
    }

    public Task<IReadOnlyList<AdoptedContent>> ScanUnownedAsync(
        UnownedScanRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AdoptedContent>>(UnownedToReturn);
  }

  private sealed class StubSourceProvider : ISourceProvider {
    public bool HandlesLocation(string location) =>
        location.StartsWith("custom.host/", StringComparison.OrdinalIgnoreCase);

    public Task<IReadOnlyList<ProvidedVersion>> ListVersionsAsync(
        SourceQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ProvidedVersion>>([new ProvidedVersion("2.0.0")]);

    public Task<ProvidedPackage> ReadPackageAsync(
        SourceQuery query, string version, CancellationToken cancellationToken) {
      byte[] manifest = Encoding.UTF8.GetBytes($$"""
          format = 4
          id = "{{query.Location}}"
          version = "{{version}}"
          [[variants.""]]
          side = "{{query.Side}}"
          platform = "{{query.Platform}}"
          [[variants."".assets]]
          type = "self"
          place = [{ src = "provider_file.txt", dest = "provider_file.txt" }]
          """);
      return Task.FromResult(new ProvidedPackage(
          manifest,
          new InMemoryArchiveReader(new() { ["provider_file.txt"] = Encoding.UTF8.GetBytes("from-provider") }),
          LocalStore: false));
    }

    public Task<ProvidedPackage?> ReadLocalAsync(
        string path, string side, string platform, CancellationToken cancellationToken) {
      if (!path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) {
        return Task.FromResult<ProvidedPackage?>(null);
      }

      byte[] manifest = Encoding.UTF8.GetBytes($$"""
          format = 4
          id = "example.com/localcontent"
          version = "1.0.0"
          [[variants.""]]
          side = "{{side}}"
          platform = "{{platform}}"
          [[variants."".assets]]
          type = "self"
          place = [{ src = "data.bin", dest = "data/data.bin" }]
          """);
      return Task.FromResult<ProvidedPackage?>(new ProvidedPackage(
          manifest,
          new InMemoryArchiveReader(new() { ["data.bin"] = File.ReadAllBytes(path) }),
          LocalStore: true,
          ContentType: "self",
          Name: "mycontent"));
    }
  }

  private sealed class InMemoryArchiveReader(Dictionary<string, byte[]> files) : Host.IArchiveReader {
    public IReadOnlyList<string> Files() => [.. files.Keys];

    public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) =>
        Task.FromResult(files[file]);

    public void Dispose() { }
  }
}
