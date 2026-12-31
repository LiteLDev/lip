using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Tests.Tui;
using Lip.Sdk.Host;

namespace Lip.Cli.Tests.Infrastructure;

/// An IEnvironment whose directories are below root.
internal sealed class RootedEnvironment(string root, HttpMessageHandler? transport = null)
    : IEnvironment {
  private static readonly HttpMessageHandler s_offline = new FakeHttpHandler(
      (request, _) => throw new HttpRequestException($"No network for {request.RequestUri}."));

  public string AppName => "lip";
  public string UserAgent => "lip-test";
  public string Platform => GameSetup.ServerPlatform;
  public string ConfigDir => Path.Join(root, "config");
  public string CacheDir => Path.Join(root, "cache");
  public string DataDir => Path.Join(root, "data");
  public string StateDir => Path.Join(root, "state");
  public string TimeZone => "UTC";
  public IReadOnlyList<string> Locales => ["en-US"];
  public Uri? ProxyFor(Uri destination) => null;
  public string? GetEnv(string name) => null;
  public HttpMessageHandler Transport => transport ?? s_offline;
}

/// Serves one body for every URL, whole or by ranges.
internal sealed class BodyServer : HttpMessageHandler {
  private readonly ConcurrentQueue<string> _requests = new();

  public BodyServer(byte[] body) => Body = body;

  public byte[] Body { get; set; }

  public bool AcceptRanges { get; set; } = true;

  /// Whether ranged requests are answered with the whole body.
  public bool IgnoreRanges { get; set; }

  public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

  /// Runs before each request is answered.
  public Func<HttpRequestMessage, CancellationToken, Task>? Before { get; set; }

  /// Wraps the body of each response.
  public Func<Stream, Stream>? Wrap { get; set; }

  /// "<url>" or "<url> <range>" for each request so far.
  public IReadOnlyList<string> Requests => [.. _requests];

  public int Ranged => _requests.Count(r => r.Contains(" bytes=", StringComparison.Ordinal));

  public static FileDownloader Downloader(string root, Func<byte[]> body, Action<string>? seen = null) {
    BodyServer server = new([]);
    server.Before = (request, _) => {
      seen?.Invoke(request.RequestUri!.AbsoluteUri);
      server.Body = body();
      return Task.CompletedTask;
    };
    return new FileDownloader(
        new SilentUserInteraction(), environment: new RootedEnvironment(root, server));
  }

  protected override async Task<HttpResponseMessage> SendAsync(
      HttpRequestMessage request, CancellationToken cancellationToken) {
    RangeItemHeaderValue? range = request.Headers.Range?.Ranges.FirstOrDefault();
    _requests.Enqueue(request.RequestUri!.AbsoluteUri
        + (range is null ? "" : $" {request.Headers.Range}"));
    if (Before is not null) {
      await Before(request, cancellationToken);
    }

    if (Status != HttpStatusCode.OK) {
      return new HttpResponseMessage(Status) { RequestMessage = request };
    }

    byte[] body = Body;
    HttpResponseMessage response = new(HttpStatusCode.OK) { RequestMessage = request };
    if (AcceptRanges) {
      response.Headers.AcceptRanges.Add("bytes");
    }

    int from = 0;
    int count = body.Length;
    if (range is not null && AcceptRanges && !IgnoreRanges) {
      from = (int)range.From!.Value;
      count = (int)(range.To ?? body.Length - 1) - from + 1;
      response.StatusCode = HttpStatusCode.PartialContent;
    }

    Stream stream = new MemoryStream(body, from, count, writable: false);
    response.Content = new StreamContent(Wrap?.Invoke(stream) ?? stream);
    response.Content.Headers.ContentLength = count;
    if (response.StatusCode == HttpStatusCode.PartialContent) {
      response.Content.Headers.ContentRange = new ContentRangeHeaderValue(
          from, from + count - 1, body.Length);
    }

    return response;
  }
}

/// Holds each arrival until count have arrived; fails after a generous timeout.
internal sealed class Rendezvous(int count) {
  private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
  private int _arrived;

  public async Task Arrive(CancellationToken cancellationToken) {
    if (Interlocked.Increment(ref _arrived) >= count) {
      _all.TrySetResult();
    }

    try {
      await _all.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    }
    catch (TimeoutException) {
      throw new InvalidOperationException(
          $"Only {Volatile.Read(ref _arrived)} of {count} requests were in progress at once.");
    }
  }
}

/// A forward-only stream over inner that gives at most chunk bytes per read.
internal sealed class ForwardStream(Stream inner, int chunk = int.MaxValue) : Stream {
  public Func<CancellationToken, Task>? BeforeRead { get; init; }

  public Action? Disposed { get; init; }

  public override bool CanRead => true;
  public override bool CanSeek => false;
  public override bool CanWrite => false;
  public override long Length => throw new NotSupportedException();
  public override long Position {
    get => throw new NotSupportedException();
    set => throw new NotSupportedException();
  }

  public override int Read(byte[] buffer, int offset, int count) =>
      inner.Read(buffer, offset, Math.Min(count, chunk));

  public override async ValueTask<int> ReadAsync(
      Memory<byte> buffer, CancellationToken cancellationToken = default) {
    if (BeforeRead is not null) {
      await BeforeRead(cancellationToken);
    }

    return await inner.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);
  }

  public override Task<int> ReadAsync(
      byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
      ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

  public override void Flush() { }
  public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
  public override void SetLength(long value) => throw new NotSupportedException();
  public override void Write(byte[] buffer, int offset, int count) =>
      throw new NotSupportedException();

  protected override void Dispose(bool disposing) {
    if (disposing) {
      Disposed?.Invoke();
      inner.Dispose();
    }

    base.Dispose(disposing);
  }
}

internal static class Archives {
  public static byte[] Zip(params (string Path, string Content)[] files) =>
      Zip(CompressionLevel.Optimal, [.. files.Select(f => (f.Path, Encoding.UTF8.GetBytes(f.Content)))]);

  public static byte[] Zip(CompressionLevel level, params (string Path, byte[] Content)[] files) {
    using MemoryStream stream = new();
    using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true)) {
      foreach ((string path, byte[] content) in files) {
        using Stream entry = zip.CreateEntry(path, level).Open();
        entry.Write(content);
      }
    }

    return stream.ToArray();
  }

  public static Dictionary<string, byte[]> Unzip(byte[] bytes) {
    using ZipArchive zip = new(new MemoryStream(bytes), ZipArchiveMode.Read);
    Dictionary<string, byte[]> files = [];
    foreach (ZipArchiveEntry entry in zip.Entries) {
      using Stream stream = entry.Open();
      using MemoryStream content = new();
      stream.CopyTo(content);
      files[entry.FullName] = content.ToArray();
    }

    return files;
  }

  public static byte[] Noise(int length, int seed = 1) {
    byte[] bytes = new byte[length];
    new Random(seed).NextBytes(bytes);
    return bytes;
  }

  public static async Task<byte[]> ReadAll(Stream stream) {
    using MemoryStream content = new();
    await stream.CopyToAsync(content, TestContext.Current.CancellationToken);
    return content.ToArray();
  }
}
