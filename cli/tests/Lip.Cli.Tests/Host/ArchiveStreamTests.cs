using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.IO.Compression;
using System.Text;
using Lip.Cli.Host;
using Lip.Cli.Tests.Infrastructure;
using Lip.Sdk;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;

namespace Lip.Cli.Tests.Host;

// REQ-SDK-003
/// Local content and host-handled assets read through streams (protocol/lip-sdk.3.scd, "host";
/// protocol/lip-package.7.scd, "Content packages", "Local paths").
public sealed class ArchiveStreamTests : IDisposable {
  private const string PackA = "11111111-2222-3333-4444-555555555555";
  private const string PackB = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
  private const string Mod = """{ "name": "MyMod", "version": "1.2.3" }""";

  private readonly string _root = Directory.CreateTempSubdirectory("lip-archive-tests-").FullName;
  private readonly RootedEnvironment _env;

  public ArchiveStreamTests() => _env = new RootedEnvironment(_root);

  public void Dispose() => Directory.Delete(_root, recursive: true);

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  private static string Pack(string uuid, string type = "data") => $$"""
      {"format_version":2,"header":{"name":"p","uuid":"{{uuid}}","version":[1,0,0]},
      "modules":[{"type":"{{type}}","uuid":"79fccc3b-7bad-4f4f-aa97-d98108e6aa33","version":[1,0,0]}]}
      """;

  private Task<ProvidedPackage?> ReadLocal(string path, IFileSystem? fs = null) =>
      new CliSourceProvider(fs ?? new FileSystem(), _env, "")
          .ReadLocalAsync(path, "server", "win-x64", Token);

  private string Write(string relative, byte[] content) {
    string path = Path.Join(_root, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllBytes(path, content);
    return path;
  }

  private string WriteDirectory(string name, params (string Path, byte[] Content)[] files) {
    foreach ((string path, byte[] content) in files) {
      Write($"{name}/{path}", content);
    }

    return Path.Join(_root, name);
  }

  private static (string, byte[]) F(string path, string content) =>
      (path, Encoding.UTF8.GetBytes(content));

  private static async Task<byte[]> Content(ProvidedPackage? package) {
    Assert.NotNull(package);
    IStreamArchiveReader reader = Assert.IsAssignableFrom<IStreamArchiveReader>(package.Archive);
    string file = Assert.Single(reader.Files());
    byte[] streamed;
    await using (Stream stream = await reader.OpenStreamAsync(file, Token)) {
      streamed = await Archives.ReadAll(stream);
    }

    Assert.Equal(streamed, await reader.OpenAsync(file, Token));
    return streamed;
  }

  private void AssertNoTemporaryFiles() =>
      Assert.Empty(Directory.Exists(_env.CacheDir) ? Directory.GetFiles(_env.CacheDir) : []);

  /// The archive that lip wrote for a directory before it streamed: each file in one write.
  private static byte[] ReferenceZip(params (string Path, byte[] Content)[] files) {
    using MemoryStream ms = new();
    using (ZipArchive zip = new(ms, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach ((string key, byte[] content) in files.OrderBy(f => f.Path, StringComparer.Ordinal)) {
        ZipArchiveEntry entry = zip.CreateEntry(key, CompressionLevel.Optimal);
        entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        entry.ExternalAttributes = 0x81A4 << 16;
        using Stream s = entry.Open();
        s.Write(content);
      }
    }

    return ms.ToArray();
  }

  private static byte[] Mixed(int length) {
    byte[] bytes = Archives.Noise(length, 7);
    for (int i = 0; i < length; i++) {
      if ((i / 50000) % 2 == 0) {
        bytes[i] = (byte)('a' + (i % 13));
      }
    }

    return bytes;
  }

  /// Marks the entry name of zip as compressed with a method that cannot be read.
  private static byte[] Unreadable(byte[] zip, string name) {
    byte[] copy = [.. zip];
    byte[] wanted = Encoding.UTF8.GetBytes(name);
    for (int i = 0; i + 46 < copy.Length; i++) {
      uint signature = BinaryPrimitives.ReadUInt32LittleEndian(copy.AsSpan(i));
      (int method, int length, int at) = signature switch {
        0x04034b50 => (8, 26, 30),
        0x02014b50 => (10, 28, 46),
        _ => (0, 0, 0),
      };
      if (at != 0 && BinaryPrimitives.ReadUInt16LittleEndian(copy.AsSpan(i + length)) == wanted.Length
          && copy.AsSpan(i + at, wanted.Length).SequenceEqual(wanted)) {
        BinaryPrimitives.WriteUInt16LittleEndian(copy.AsSpan(i + method), 99);
      }
    }

    return copy;
  }

  [Fact]
  public async Task LocalFile_IsStreamedAsItIs() {
    byte[] zip = Archives.Zip(("manifest.json", Mod), ("mod.dll", "binary"));
    string path = Write("thing.mcmod", zip);

    ProvidedPackage? package = await ReadLocal(path);
    using (package?.Archive) {
      Assert.Equal("mcmod", package!.ContentType);
      Assert.Equal(["thing.mcmod"], package.Archive!.Files());
      Assert.Equal(zip, await Content(package));
    }

    File.Delete(path);
    AssertNoTemporaryFiles();
  }

  [Fact]
  public async Task LocalFile_DetectionReadsOnlyTheEntriesItNeeds() {
    string path = Write("thing.zip", Unreadable(
        Archives.Zip(("manifest.json", Mod), ("mod.dll", "binary")), "mod.dll"));

    ProvidedPackage? package = await ReadLocal(path);
    using (package?.Archive) {
      Assert.Equal("mcmod", package?.ContentType);
    }
  }

  [Theory]
  [InlineData(CompressionLevel.Optimal)]
  [InlineData(CompressionLevel.NoCompression)]
  public async Task LocalAddon_DetectionReadsOnlyTheManifestsOfItsPacks(CompressionLevel level) {
    byte[] inner = Unreadable(
        Archives.Zip(level, F("manifest.json", Pack(PackA)), F("data.bin", "payload")), "data.bin");
    string path = Write("addon.zip", Archives.Zip(level, ("inner.mcpack", inner)));

    ProvidedPackage? package = await ReadLocal(path);
    using (package?.Archive) {
      Assert.Equal("mcaddon", package?.ContentType);
    }

    AssertNoTemporaryFiles();
  }

  [Fact]
  public async Task LocalAddon_LargeNestedPack_LeavesNoTemporaryFile() {
    byte[] inner = Archives.Zip(
        CompressionLevel.Fastest, F("manifest.json", Pack(PackA)), ("data.bin", Archives.Noise(12 << 20)));
    string path = Write("addon.mcaddon", Archives.Zip(CompressionLevel.Fastest, ("inner.mcpack", inner)));

    ProvidedPackage? package = await ReadLocal(path);
    using (package?.Archive) {
      Assert.Equal("mcaddon", package?.ContentType);
      AssertNoTemporaryFiles();
    }
  }

  [Theory]
  [InlineData("not a zip")]
  [InlineData("")]
  public async Task LocalFile_NotAZip_IsNoContent(string content) {
    string path = Write("x.mcpack", Encoding.UTF8.GetBytes(content));
    Assert.Null(await ReadLocal(path));
    File.Delete(path);
  }

  [Fact]
  public async Task LocalFile_UnsafeEntry_IsNoContent() {
    string path = Write("x.mcmod", Archives.Zip(("manifest.json", Mod), ("../evil", "x")));
    Assert.Null(await ReadLocal(path));
    File.Delete(path);
  }

  [Theory]
  [InlineData(300_000)]
  [InlineData(24 << 20)]
  public async Task LocalDirectory_KeepsTheBytesOfItsArchive(int size) {
    (string, byte[])[] files = [
      F("level.dat", "level"), F("levelname.txt", "World"), F("empty", ""),
      ("db/000001.ldb", Mixed(size)), ("db/ünïcode.txt", Mixed(1000)),
    ];
    string path = WriteDirectory("w", files);

    ProvidedPackage? package = await ReadLocal(path);
    using (package?.Archive) {
      byte[] content = await package!.Archive!.OpenAsync("w.mcworld", Token);
      Assert.True(ReferenceZip(files).AsSpan().SequenceEqual(content));
    }

    AssertNoTemporaryFiles();
  }

  [Theory]
  [InlineData("manifest.json", Mod, "mcmod")]
  [InlineData("levelname.txt", "World", "mcworld")]
  [InlineData("manifest.json", null, "mcpack")]
  public async Task LocalDirectory_IsArchivedOnlyWhenRead(string marker, string? text, string type) {
    RecordingFileSystem fs = new();
    string dir = fs.Path.GetFullPath("content");
    fs.Inner.AddFile(fs.Path.Join(dir, marker), new MockFileData(text ?? Pack(PackA)));
    if (type == "mcworld") {
      fs.Inner.AddFile(fs.Path.Join(dir, "level.dat"), new MockFileData("level"));
    }

    fs.Inner.AddFile(fs.Path.Join(dir, "sub", "data.bin"), new MockFileData("payload"));

    ProvidedPackage? package = await ReadLocal(dir, fs);
    using (package?.Archive) {
      Assert.Equal(type, package?.ContentType);
      Assert.Equal(0, fs.AccessesOf("data.bin"));
      Assert.Empty(fs.Walks);

      Dictionary<string, byte[]> files = Archives.Unzip(await Content(package));
      Assert.Equal("payload"u8.ToArray(), files["sub/data.bin"]);
      Assert.Equal(1, fs.AccessesOf("data.bin"));
    }
  }

  [Fact]
  public async Task LocalDirectory_WithNestedPacks_IsDetected() {
    string path = WriteDirectory("addon",
        ("a.mcpack", Archives.Zip(("manifest.json", Pack(PackA)))),
        F("b/manifest.json", Pack(PackB)),
        F("broken.mcpack", "nope"));

    ProvidedPackage? package = await ReadLocal(path);
    using (package?.Archive) {
      Assert.Equal("mcaddon", package?.ContentType);
      Assert.Equal(3, Archives.Unzip(await Content(package)).Count);
    }
  }

  [Fact]
  public async Task LocalDirectory_ConcurrentReads_GiveTheSameBytes() {
    string path = WriteDirectory("w", F("level.dat", "level"), ("db/x", Mixed(200_000)));
    ProvidedPackage? package = await ReadLocal(path);
    using (package?.Archive) {
      IStreamArchiveReader reader = Assert.IsAssignableFrom<IStreamArchiveReader>(package!.Archive);
      byte[][] all = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () => {
        await using Stream stream = await reader.OpenStreamAsync("w.mcworld", Token);
        return await Archives.ReadAll(stream);
      }, Token)));
      Assert.All(all, bytes => Assert.Equal(all[0], bytes));
    }
  }

  [Fact]
  public async Task Readers_RejectUnknownFilesAndCancellation() {
    string path = Write("thing.mcmod", Archives.Zip(("manifest.json", Mod)));
    ProvidedPackage? package = await ReadLocal(path);
    using (package?.Archive) {
      IStreamArchiveReader reader = Assert.IsAssignableFrom<IStreamArchiveReader>(package!.Archive);
      await Assert.ThrowsAsync<FileNotFoundException>(() => reader.OpenStreamAsync("nope", Token));
      await Assert.ThrowsAnyAsync<OperationCanceledException>(
          () => reader.OpenStreamAsync("thing.mcmod", new CancellationToken(true)));
    }
  }

  /// An archive of the SDK that may be read only through streams.
  private sealed class StreamOnly(Dictionary<string, byte[]> files, bool seekable)
      : IStreamArchiveReader {
    private int _open;

    public ConcurrentQueue<string> Opened { get; } = new();

    public bool Disposed { get; private set; }

    public int Open => Volatile.Read(ref _open);

    public IReadOnlyList<string> Files() => [.. files.Keys];

    public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException($"'{file}' was read whole.");

    public Task<Stream> OpenStreamAsync(string file, CancellationToken cancellationToken = default) {
      ObjectDisposedException.ThrowIf(Disposed, this);
      Opened.Enqueue(file);
      Interlocked.Increment(ref _open);
      Stream stream = new Tracked(files[file], () => Interlocked.Decrement(ref _open));
      return Task.FromResult<Stream>(seekable ? stream : new ForwardStream(stream));
    }

    public void Dispose() => Disposed = true;

    private sealed class Tracked(byte[] bytes, Action closed) : MemoryStream(bytes, writable: false) {
      private Action? _closed = closed;

      protected override void Dispose(bool disposing) {
        Interlocked.Exchange(ref _closed, null)?.Invoke();
        base.Dispose(disposing);
      }
    }
  }

  private Task<AssetPlanResult> Plan(string type, IArchiveReader archive) =>
      new CliAssetHandler(new FileSystem(), _env.CacheDir).PlanInstallAsync(
          new AssetPlanRequest(_root, "example.com/p", "1.0.0", type, $"x.{type}", archive), Token);

  [Theory]
  [InlineData("mcmod", "manifest.json", Mod, "mods/MyMod/manifest.json")]
  [InlineData("mcpack", "manifest.json", null, $"behavior_packs/{PackA}/manifest.json")]
  [InlineData("mcaddon", "a/manifest.json", null, $"behavior_packs/{PackA}/manifest.json")]
  [InlineData("mcworld", "levelname.txt", "Named", "worlds/Named/levelname.txt")]
  public async Task Plan_ReadsThroughStreams(string type, string file, string? text, string dest) {
    Dictionary<string, byte[]> files = new() { [file] = Encoding.UTF8.GetBytes(text ?? Pack(PackA)) };
    if (type == "mcworld") {
      files["level.dat"] = [1];
    }

    using StreamOnly archive = new(files, seekable: false);
    AssetPlanResult plan = await Plan(type, archive);

    Assert.Contains(dest, plan.Writes.Select(w => w.Dest));
    Assert.Equal([file], archive.Opened.Distinct());
    Assert.Equal(0, archive.Open);
  }

  [Theory]
  [InlineData(true, 1000)]
  [InlineData(false, 1000)]
  public async Task Plan_NestedPacks_OutliveTheArchiveAndStream(bool seekable, int size) {
    byte[] payload = Archives.Noise(size);
    byte[] inner = Archives.Zip(
        CompressionLevel.NoCompression, F("manifest.json", Pack(PackA)), ("data.bin", payload));
    StreamOnly archive = new(new() { ["a.mcpack"] = inner }, seekable);

    AssetPlanResult plan = await Plan("mcaddon", archive);
    archive.Dispose();
    Assert.Equal(0, archive.Open);

    PlannedWrite write = Assert.Single(plan.Writes, w => w.SourceKey == "data.bin");
    using (write.SourceArchive) {
      IStreamArchiveReader nested = Assert.IsAssignableFrom<IStreamArchiveReader>(write.SourceArchive);
      byte[][] all = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(async () => {
        string key = i % 2 == 0 ? "data.bin" : "manifest.json";
        await using Stream stream = await nested.OpenStreamAsync(key, Token);
        return await Archives.ReadAll(stream);
      }, Token)));
      Assert.True(payload.AsSpan().SequenceEqual(all[0]));
      Assert.Equal(Encoding.UTF8.GetBytes(Pack(PackA)), all[1]);
      byte[] whole = await nested.OpenAsync("data.bin", Token);
      Assert.True(payload.AsSpan().SequenceEqual(whole));
    }

    AssertNoTemporaryFiles();
  }

  [Fact]
  public async Task Plan_NestedFileThatIsNoZip_Fails() {
    using StreamOnly archive = new(new() { ["a.mcpack"] = "nope"u8.ToArray() }, seekable: false);
    LipException ex = await Assert.ThrowsAsync<LipException>(() => Plan("mcaddon", archive));
    Assert.Equal(ErrorCodes.PkgInvalidPackage, ex.Code);
    Assert.Equal(0, archive.Open);
  }

  [Theory]
  [InlineData(100)]
  [InlineData(10 << 20)]
  public async Task Engine_InstallsLocalContentThroughTheStreamsOfLip(int size) {
    byte[] payload = Archives.Noise(size);
    string workspace = Directory.CreateDirectory(Path.Join(_root, "ws")).FullName;
    Write("ws/.lip/state.json", Encoding.UTF8.GetBytes("""
        { "format": 4, "side": "server", "platform": "win-x64",
          "game": { "build": "1.26.60.6", "build_hint": "windows" }, "packages": [] }
        """));
    FileSystem fs = new();
    Engine engine = EngineFactory.Open(workspace, new EngineOptions("server", "win-x64", ""),
        new HostServices(
            _env,
            GameProvider: new FakeGameProvider(fs),
            AssetHandler: new CliAssetHandler(fs, _env.CacheDir),
            SourceProvider: new CliSourceProvider(fs, _env, "")));
    string addon = Write("addon.mcaddon", Archives.Zip(CompressionLevel.Optimal,
        ("a.mcpack", Archives.Zip(
            CompressionLevel.Fastest, F("manifest.json", Pack(PackA)), ("a.txt", payload))),
        ("b.mcpack", Archives.Zip(("manifest.json", Pack(PackB, "resources")), ("b.txt", "B")))));
    string world = WriteDirectory("w", F("level.dat", "level"), ("db/x", payload));

    await engine.InstallAsync([addon, world], new OperationOptions(), Token);

    Assert.True(payload.AsSpan().SequenceEqual(
        File.ReadAllBytes(Path.Join(workspace, "behavior_packs", PackA, "a.txt"))));
    Assert.Equal("B", File.ReadAllText(Path.Join(workspace, "resource_packs", PackB, "b.txt")));
    Assert.True(payload.AsSpan().SequenceEqual(
        File.ReadAllBytes(Path.Join(workspace, "worlds", "w", "db", "x"))));
    Assert.Empty(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories));
  }
}
