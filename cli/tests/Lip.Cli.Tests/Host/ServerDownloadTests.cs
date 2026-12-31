using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Tests.Infrastructure;
using Lip.Sdk.Host;
using Moq;
using GameVersion = Lip.Sdk.Versions.GameVersion;

namespace Lip.Cli.Tests.Host;

/// Downloading the archive of the server into the cache (protocol/lip-package.7.scd, "The
/// server"; protocol/lip-userspace.7.scd, "Cache").
public sealed class ServerDownloadTests : IDisposable {
  private const string Build = "1.26.70.3";
  private const string Url =
      $"https://www.minecraft.net/bedrockdedicatedserver/bin-win/bedrock-server-{Build}.zip";

  private static readonly Lazy<(byte[] Zip, byte[] Server)> s_large = new(() => {
    byte[] server = Archives.Noise(12 << 20);
    return (Archives.Zip(CompressionLevel.NoCompression, ("bedrock_server.exe", server)), server);
  });

  private readonly string _root = Directory.CreateTempSubdirectory("lip-download-tests-").FullName;
  private readonly string _workspace;
  private readonly string _cache;
  private readonly string _entry;
  private readonly byte[] _zip = Archives.Zip(
      ("bedrock_server.exe", "server"), ("definitions/a.json", "{}"));
  private readonly BodyServer _server;
  private readonly ConcurrentQueue<Progress> _progress = new();
  private readonly Mock<IUserInteraction> _ui = new();

  public ServerDownloadTests() {
    _workspace = Directory.CreateDirectory(Path.Join(_root, "ws")).FullName;
    _cache = Path.Join(_root, "cache");
    _entry = Path.Join(
        _cache, "http-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Url))));
    _server = new BodyServer(_zip);
    _ui.Setup(u => u.ReportProgress(It.IsAny<Progress>(), It.IsAny<string>()))
        .Callback((Progress p, string _) => _progress.Enqueue(p))
        .Returns(Task.CompletedTask);
  }

  public void Dispose() => Directory.Delete(_root, recursive: true);

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  private Task Install(CancellationToken? token = null, IFileSystem? fs = null) {
    GameVersion game = Versions.ParseGame(Build)!;
    FileDownloader downloader = new(_ui.Object, environment: new RootedEnvironment(_root, _server));
    BdsGameProvider provider = new(
        fs ?? new FileSystem(), _ui.Object, downloader,
        listBuilds: (_, _) => Task.FromResult<IReadOnlyList<GameVersion>>([game]));
    return provider.InstallAsync(
        _workspace, game, "windows", Mock.Of<IReporter>(), token ?? Token);
  }

  private void Cache(byte[] content) {
    Directory.CreateDirectory(_cache);
    File.WriteAllBytes(_entry, content);
  }

  private void AssertInstalled(string content = "server") {
    Assert.Equal(content, File.ReadAllText(Path.Join(_workspace, "bedrock_server.exe")));
    using JsonDocument record = JsonDocument.Parse(
        File.ReadAllText(Path.Join(_workspace, ".lip", "server-files.json")));
    Assert.Contains(
        "bedrock_server.exe",
        record.RootElement.GetProperty("files").EnumerateArray().Select(f => f.GetString()));
  }

  private void AssertOnlyEntry(byte[] expected) {
    Assert.All(
        Directory.GetFiles(_cache), f => Assert.Contains(f, (string[])[_entry, _entry + ".meta"]));
    Assert.Equal(expected, File.ReadAllBytes(_entry));
  }

  private string[] CacheFiles() => Directory.Exists(_cache) ? Directory.GetFiles(_cache) : [];

  [Fact]
  public async Task Install_CachesTheArchiveThroughATemporaryFile() {
    string[] during = [];
    _server.Wrap = body => new ForwardStream(body, 16) {
      BeforeRead = _ => {
        during = CacheFiles();
        return Task.CompletedTask;
      },
    };

    await Install();

    AssertInstalled();
    Assert.Equal([Url], _server.Requests);
    string temporary = Assert.Single(during);
    Assert.EndsWith(".tmp", temporary);
    AssertOnlyEntry(_zip);
  }

  [Fact]
  public async Task Install_ReusesAValidCachedArchive() {
    Cache(_zip);
    _server.Status = HttpStatusCode.ServiceUnavailable;

    await Install();

    AssertInstalled();
    Assert.Empty(_server.Requests);
    AssertOnlyEntry(_zip);
  }

  [Fact]
  public async Task Install_Again_ReusesWhatItCached() {
    await Install();
    using (JsonDocument meta = JsonDocument.Parse(File.ReadAllText(_entry + ".meta"))) {
      Assert.Equal(
          Convert.ToHexStringLower(SHA256.HashData(_zip)),
          meta.RootElement.GetProperty("sha256").GetString());
      Assert.True(DateTimeOffset.TryParse(
          meta.RootElement.GetProperty("fetched").GetString(), out _));
    }

    _server.Status = HttpStatusCode.ServiceUnavailable;
    await Install();
    Assert.Single(_server.Requests);

    // Damage after it was cached is found all the same.
    _server.Status = HttpStatusCode.OK;
    File.WriteAllBytes(_entry, Corrupted());
    await Install();
    Assert.Equal(2, _server.Requests.Count);
    AssertInstalled();
    AssertOnlyEntry(_zip);
  }

  [Theory]
  [InlineData("garbage")]
  [InlineData("truncated")]
  [InlineData("corrupt")]
  public async Task Install_DamagedCachedArchive_IsDownloadedAgain(string damage) {
    byte[] damaged = damage switch {
      "garbage" => Encoding.UTF8.GetBytes("<html>not a zip</html>"),
      "truncated" => _zip[..(_zip.Length / 2)],
      _ => Corrupted(),
    };
    Cache(damaged);

    await Install();

    AssertInstalled();
    Assert.Single(_server.Requests);
    AssertOnlyEntry(_zip);
  }

  private static byte[] Corrupted() {
    byte[] zip = Archives.Zip(
        CompressionLevel.NoCompression, ("bedrock_server.exe", "MARKER-MARKER"u8.ToArray()));
    int at = zip.AsSpan().IndexOf("MARKER-MARKER"u8);
    zip[at] ^= 0x20;
    return zip;
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Install_DownloadedArchiveInvalid_FailsOnceAndChangesNothing(bool cached) {
    if (cached) {
      Cache("damaged"u8.ToArray());
    }

    _server.Body = "still not a zip"u8.ToArray();
    string kept = Path.Join(_workspace, "definitions", "old.json");
    Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
    File.WriteAllText(kept, "old");

    await Assert.ThrowsAnyAsync<Exception>(() => Install());

    Assert.Single(_server.Requests);
    Assert.True(File.Exists(kept));
    Assert.Empty(CacheFiles());
  }

  [Fact]
  public async Task Install_LargeArchive_IsDownloadedInParallelRanges() {
    // REQ-WKS-009: independent transfers of one operation overlap.
    _server.Body = s_large.Value.Zip;
    Rendezvous together = new(2);
    _server.Before = (request, ct) =>
        request.Headers.Range is null ? Task.CompletedTask : together.Arrive(ct);

    await Install();

    Assert.True(_server.Ranged >= 2, string.Join(", ", _server.Requests));
    Assert.Single(_server.Requests, r => r == Url);
    AssertOnlyEntry(s_large.Value.Zip);
    Assert.True(s_large.Value.Server.AsSpan().SequenceEqual(
        File.ReadAllBytes(Path.Join(_workspace, "bedrock_server.exe"))));
    Progress[] progress = [.. _progress];
    Assert.True(progress[^1].Done);
    Assert.Equal(s_large.Value.Zip.Length, progress[^1].Current);
    Assert.Equal(progress.Select(p => p.Current).Order(), progress.Select(p => p.Current));
  }

  [Fact]
  public async Task Install_RangesRefused_FallsBackToOneStream() {
    _server.Body = s_large.Value.Zip;
    _server.IgnoreRanges = true;

    await Install();

    Assert.True(_server.Ranged > 0);
    AssertOnlyEntry(s_large.Value.Zip);
    Assert.Equal(
        s_large.Value.Server.Length, new FileInfo(Path.Join(_workspace, "bedrock_server.exe")).Length);
  }

  [Fact]
  public async Task Install_WithoutRanges_UsesOneStream() {
    _server.Body = s_large.Value.Zip;
    _server.AcceptRanges = false;

    await Install();

    Assert.Equal([Url], _server.Requests);
    AssertOnlyEntry(s_large.Value.Zip);
  }

  [Fact]
  public async Task Install_LargeArchiveOnAnotherFileSystem_IsCached() {
    _server.Body = s_large.Value.Zip;
    MockFileSystem fs = new();
    fs.Directory.CreateDirectory(_workspace);

    await Install(fs: fs);

    Assert.True(s_large.Value.Zip.AsSpan().SequenceEqual(fs.File.ReadAllBytes(_entry)));
    Assert.Equal(
        s_large.Value.Server.Length,
        fs.FileInfo.New(Path.Join(_workspace, "bedrock_server.exe")).Length);
  }

  [Fact]
  public async Task Install_ProgressIsThrottled() {
    _server.Body = Archives.Zip(
        CompressionLevel.NoCompression, ("bedrock_server.exe", Archives.Noise(200_000)));
    _server.Wrap = body => new ForwardStream(body, 100);

    Stopwatch watch = Stopwatch.StartNew();
    await Install();

    Progress[] progress = [.. _progress];
    Assert.InRange(progress.Length, 2, 10 + (int)(watch.ElapsedMilliseconds / 50));
    Assert.Equal(0, progress[0].Current);
    Assert.False(progress[0].Done);
    Assert.True(progress[^1].Done);
    Assert.Equal(_server.Body.Length, progress[^1].Current);
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, true)]
  public async Task Install_Cancelled_StopsAndLeavesNothing(bool large, bool inBody) {
    if (large) {
      _server.Body = s_large.Value.Zip;
    }

    using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
    int blocked = 0;
    async Task Block(CancellationToken ct) {
      if (Interlocked.Exchange(ref blocked, 1) == 1) {
        ct.ThrowIfCancellationRequested();
        return;
      }

      await cancel.CancelAsync();
      await Task.Delay(TimeSpan.FromSeconds(8), ct);
    }

    if (inBody) {
      _server.Wrap = body => new ForwardStream(body, 64) { BeforeRead = Block };
    } else {
      _server.Before = (_, ct) => Block(ct);
    }

    Stopwatch watch = Stopwatch.StartNew();
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Install(cancel.Token));

    Assert.True(watch.Elapsed < TimeSpan.FromSeconds(6), $"Took {watch.Elapsed}.");
    Assert.Empty(CacheFiles());
    Assert.Empty(Directory.GetFileSystemEntries(_workspace));
    if (inBody) {
      Assert.True(_progress.Last().Done);
    }
  }

  [Fact]
  public async Task Install_TwiceAtOnce_BothSucceed() {
    Rendezvous together = new(2);
    _server.Before = (_, ct) => together.Arrive(ct);
    FileDownloader downloader = new(_ui.Object, environment: new RootedEnvironment(_root, _server));
    GameVersion game = Versions.ParseGame(Build)!;
    BdsGameProvider provider = new(
        new FileSystem(), _ui.Object, downloader,
        listBuilds: (_, _) => Task.FromResult<IReadOnlyList<GameVersion>>([game]));
    string other = Directory.CreateDirectory(Path.Join(_root, "other")).FullName;

    await Task.WhenAll(
        provider.InstallAsync(_workspace, game, "windows", Mock.Of<IReporter>(), Token),
        provider.InstallAsync(other, game, "windows", Mock.Of<IReporter>(), Token));

    AssertInstalled();
    Assert.True(File.Exists(Path.Join(other, "bedrock_server.exe")));
    AssertOnlyEntry(_zip);
  }

  [Fact]
  public async Task DownloadFile_WritesTheBodyBeforeValidating() {
    _server.Body = s_large.Value.Zip;
    FileDownloader downloader = new(_ui.Object, environment: new RootedEnvironment(_root, _server));
    string target = Path.Join(_root, "file.bin");
    byte[]? seen = null;

    await downloader.DownloadFile(
        Url, new FileSystem().FileInfo.New(target), _ => seen = File.ReadAllBytes(target));

    Assert.True(s_large.Value.Zip.AsSpan().SequenceEqual(seen));
  }
}
