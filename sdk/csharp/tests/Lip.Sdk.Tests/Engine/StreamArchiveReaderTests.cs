using System.Text;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.Sources;

namespace Lip.Sdk.Tests.Engine;

// REQ-SDK-003
/// Streamed access to archives between the SDK and its host (protocol/lip-sdk.3.scd, "host").
public sealed class StreamArchiveReaderTests {
  private static readonly byte[] s_content = [.. Enumerable.Range(0, 200_000).Select(i => (byte)(i * 31))];

  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  // REQ-SDK-003
  [Fact]
  public async Task HostStream_IsReadByTheEngine() {
    FixturePackage package = new("provided.example/a", "1.0.0");
    using ConformanceEngine ws = new(available: [package]);
    ws.WriteState([]);
    HostArchive archive = new(s_content);
    ws.Provide = p => new ProvidedPackage(p.Toml("server"), archive);

    await ws.Engine.InstallAsync([package.Id], new OperationOptions(), Ct);

    Assert.Equal(s_content, File.ReadAllBytes(ws.PathOf(package.File)));
    archive.AssertStreamed();
  }

  // REQ-SDK-003
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task HostStream_OfLocalContent_IsReadByTheEngine(bool localStore) {
    FixturePackage package = new("example.com/a", "1.0.0");
    using ConformanceEngine ws = new();
    ws.WriteState([]);
    string incoming = Path.Join(Path.GetDirectoryName(ws.Workspace)!, "content.bin");
    File.WriteAllText(incoming, "raw");
    HostArchive archive = new(s_content);
    ws.ProvideLocal = _ => new ProvidedPackage(package.Toml("server"), archive, localStore);

    await ws.Engine.InstallAsync([incoming], new OperationOptions(), Ct);

    Assert.Equal(s_content, File.ReadAllBytes(ws.PathOf(package.File)));
    archive.AssertStreamed();
  }

  // REQ-SDK-003
  [Fact]
  public async Task HostStream_IsReadByReadLocal() {
    FixturePackage package = new("example.com/a", "1.0.0");
    using ConformanceEngine ws = new();
    ws.WriteState([]);
    string incoming = Path.Join(Path.GetDirectoryName(ws.Workspace)!, "content.bin");
    File.WriteAllText(incoming, "raw");
    HostArchive archive = new(s_content);
    ws.ProvideLocal = _ => new ProvidedPackage(package.Toml("server"), archive, true);

    string stored = await ws.Engine.StoreAsync(await ws.Engine.ReadLocalAsync(incoming, Ct), Ct);
    archive.AssertStreamed();
    await ws.Engine.InstallAsync([stored], new OperationOptions(), Ct);
    Assert.Equal(s_content, File.ReadAllBytes(ws.PathOf(package.File)));
  }

  // REQ-SDK-003
  [Fact]
  public async Task HostStream_OfAPlannedWrite_IsReadByTheEngine() {
    FixturePackage package = new("provided.example/a", "1.0.0", Assets: ["mcpack"]);
    using ConformanceEngine ws = new(available: [package]);
    ws.WriteState([]);
    HostArchive archive = new(s_content);
    ws.PlanAsset = _ => Task.FromResult(
        new AssetPlanResult([new PlannedWrite("out/data", archive, "data")]));

    await ws.Engine.InstallAsync([package.Id], new OperationOptions(), Ct);

    Assert.Equal(s_content, File.ReadAllBytes(ws.PathOf("out/data")));
    archive.AssertStreamed();
  }

  // REQ-SDK-003
  [Theory]
  [InlineData("urls = [\"https://assets.example/a.zip\"]")]
  [InlineData("src = \"inner.zip\"")]
  public async Task SdkStream_GivenToTheAssetHandler_EqualsOpen(string origin) {
    FixturePackage package = new(
        "provided.example/a", "1.0.0",
        AssetsToml: $"[[variants.\"\".assets]]\ntype = \"mcpack\"\n{origin}\n");
    using ConformanceEngine ws = new(available: [package]);
    ws.WriteState([]);
    byte[] zip = ConformanceEngine.Zip(("data", s_content), ("dir/empty", []));
    ws.Serve = (_, _) => Task.FromResult<HttpResponseMessage?>(ConcurrentWorkspace.Answer(zip));
    ws.Provide = p => new ProvidedPackage(p.Toml("server"), new PlainArchive(new() {
      ["data"] = s_content,
      ["inner.zip"] = zip,
    }));
    int read = 0;
    ws.PlanAsset = async request => {
      foreach (string file in request.Archive.Files()) {
        await AssertSame(request.Archive, file);
        read++;
      }

      return new AssetPlanResult([new PlannedWrite("out/data", request.Archive, "data")]);
    };

    await ws.Engine.InstallAsync([package.Id], new OperationOptions(), Ct);

    Assert.True(read > 0);
    Assert.Equal(s_content, File.ReadAllBytes(ws.PathOf("out/data")));
  }

  // REQ-SDK-003
  [Fact]
  public async Task SdkStream_OfSources_EqualsOpen() {
    using ConformanceEngine ws = new();
    ws.WriteFile("dir/data", s_content);
    ws.WriteFile("a.zip", ConformanceEngine.Zip(("data", s_content)));
    foreach (IArchiveSource source in new[] {
      Lip.Sdk.Sources.Sources.Directory(ws.PathOf("dir")),
      Lip.Sdk.Sources.Sources.Zip(ws.PathOf("a.zip")),
    }) {
      using (source) {
        Assert.Equal(s_content, await AssertSame(source, "data"));
      }
    }
  }

  private static async Task<byte[]> AssertSame(IArchiveReader archive, string file) {
    IStreamArchiveReader streams = Assert.IsAssignableFrom<IStreamArchiveReader>(archive);
    byte[] expected = await archive.OpenAsync(file, Ct);
    await using Stream stream = await streams.OpenStreamAsync(file, Ct);
    using MemoryStream copy = new();
    await stream.CopyToAsync(copy, Ct);
    Assert.Equal(expected, copy.ToArray());
    return expected;
  }

  private sealed class PlainArchive(Dictionary<string, byte[]> files) : IArchiveReader {
    public IReadOnlyList<string> Files() => [.. files.Keys];

    public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) =>
        Task.FromResult(files[file]);

    public void Dispose() { }
  }

  /// A host archive that gives a stream which cannot seek.
  private sealed class HostArchive(byte[] content) : IStreamArchiveReader {
    private readonly List<ForwardStream> _opened = [];
    private int _whole;

    public IReadOnlyList<string> Files() => ["data"];

    public Task<byte[]> OpenAsync(string file, CancellationToken cancellationToken = default) {
      Interlocked.Increment(ref _whole);
      return Task.FromResult(Encoding.UTF8.GetBytes("wrong"));
    }

    public Task<Stream> OpenStreamAsync(string file, CancellationToken cancellationToken = default) {
      ForwardStream stream = new(content);
      lock (_opened) {
        _opened.Add(stream);
      }

      return Task.FromResult<Stream>(stream);
    }

    public void AssertStreamed() {
      Assert.Equal(0, _whole);
      Assert.NotEmpty(_opened);
      Assert.All(_opened, s => Assert.True(s.Closed, "A stream was not closed."));
    }

    public void Dispose() { }
  }

  private sealed class ForwardStream(byte[] content) : Stream {
    private readonly MemoryStream _inner = new(content, writable: false);

    public bool Closed { get; private set; }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position {
      get => throw new NotSupportedException();
      set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        _inner.Read(buffer, offset, Math.Min(count, 7000));

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();

    protected override void Dispose(bool disposing) {
      Closed = true;
      base.Dispose(disposing);
    }
  }
}
