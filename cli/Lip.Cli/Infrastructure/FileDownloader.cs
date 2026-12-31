using System.Diagnostics;
using System.Globalization;
using System.IO.Abstractions;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Flurl;
using Lip.Cli.Host;
using Lip.Cli.Internal;
using Lip.Sdk.Config;
using Lip.Sdk.Host;

namespace Lip.Cli.Infrastructure;

/// Host-local HTTP file downloader for CLI-only downloads (BDS server zip, Wine/VC++ runtime,
/// self-update archives), routing through IEnvironment.Transport and Config.Rewrite.
public interface IFileDownloader {
  Task DownloadFile(Url url, IFileInfo destination, Action<Url>? validate = null);

  Task<byte[]> Download(Url url, Action<byte[], Url>? validate = null, bool direct = false);
}

/// A downloader that keeps what it downloads in the cache (protocol/lip-userspace.7.scd, "Cache").
internal interface ICachedFileDownloader {
  /// The content of url, opened for reading from the entry http-&lt;H&gt; of the cache in fs,
  /// which is downloaded there when missing, and once more when check finds the entry damaged.
  /// check throws InvalidDataException for content that is not what was asked for; its second
  /// argument is true when the content may have changed since it was downloaded.
  Task<Stream> OpenCachedAsync(
      string url,
      IFileSystem fs,
      Func<Stream, bool, CancellationToken, Task> check,
      CancellationToken cancellationToken);

  /// Deletes the entry of url, whose content turned out damaged while it was read.
  void Forget(string url, IFileSystem fs);
}

/// A large body from a server that accepts byte ranges is downloaded to a file in several
/// ranges at once, each written at its offset; when a range is not given as asked, the body is
/// downloaded again whole.
public sealed class FileDownloader(
    IUserInteraction userInteraction,
    string? githubProxy = null,
    IEnvironment? environment = null) : IFileDownloader, ICachedFileDownloader {
  private const long SegmentedFrom = 8 << 20;
  private const int Segments = 8;
  private const int BufferSize = 81920;

  private static long s_downloads;

  private readonly IUserInteraction _ui = userInteraction;
  private readonly string _githubProxy = githubProxy ?? "";
  private readonly IEnvironment _env = environment ?? Invocation.Current.Environment;

  public async Task DownloadFile(Url url, IFileInfo destination, Action<Url>? validate = null) {
    await FromFirstAddress(url, direct: false, async address => {
      RunTrace.Write("download", $"Downloading {address} to {destination.FullName}");
      await FetchToFile(
          address,
          () => destination.FileSystem.File.Create(destination.FullName),
          CancellationToken.None);
      destination.Refresh();
      validate?.Invoke(address);
      return true;
    });
  }

  public async Task<byte[]> Download(
      Url url, Action<byte[], Url>? validate = null, bool direct = false) =>
      await FromFirstAddress(url, direct, async address => {
        RunTrace.Write("download", $"Downloading {address} into memory");
        byte[] content = await FetchBytes(address);
        validate?.Invoke(content, address);
        return content;
      });

  async Task<Stream> ICachedFileDownloader.OpenCachedAsync(
      string url,
      IFileSystem fs,
      Func<Stream, bool, CancellationToken, Task> check,
      CancellationToken cancellationToken) {
    cancellationToken.ThrowIfCancellationRequested();
    string key = KeyOf(url);
    string entry = fs.Path.Join(_env.CacheDir, key);

    if (await OpenChecked(fs, entry, check, cancellationToken) is { } cached) {
      RunTrace.Write("download", $"{url} is cached in {entry}");
      return cached;
    }

    fs.Directory.CreateDirectory(_env.CacheDir);
    string temporary = CliCache.TemporaryPath(fs, _env.CacheDir);
    try {
      string sha256 = await FromFirstAddress(url, direct: false, async address => {
        RunTrace.Write("download", $"Downloading {address} to {entry}");
        await FetchToFile(address, () => fs.File.Create(temporary), cancellationToken);
        await using Stream written = OpenShared(fs, temporary);
        await check(written, false, cancellationToken);
        return await Sha256(written, cancellationToken);
      });
      cancellationToken.ThrowIfCancellationRequested();

      try {
        fs.File.Move(temporary, entry, overwrite: true);
      }
      catch (Exception ex) when (FileSystemHelpers.IsFileError(ex) && fs.File.Exists(entry)) {
        // Another download of the same URL put its entry there first, and holds it.
        RunTrace.Write("download", $"Keeping the entry {entry} of another download: {ex.Message}");
        return await OpenChecked(fs, entry, check, cancellationToken)
            ?? throw new IOException($"Cannot keep the download of {url} in {entry}.", ex);
      }

      await WriteMeta(fs, key, sha256);
      return OpenShared(fs, entry);
    }
    finally {
      CliCache.TryDelete(fs, temporary);
    }
  }

  void ICachedFileDownloader.Forget(string url, IFileSystem fs) {
    string entry = fs.Path.Join(_env.CacheDir, KeyOf(url));
    CliCache.TryDelete(fs, entry);
    CliCache.TryDelete(fs, entry + ".meta");
  }

  private static string KeyOf(string url) {
    int fragment = url.IndexOf('#');
    return CliCache.HttpKey(fragment < 0 ? url : url[..fragment]);
  }

  /// Opens an entry so that others may read, replace or delete it meanwhile.
  private static Stream OpenShared(IFileSystem fs, string path) =>
      fs.File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

  /// The entry opened, or null when there is none or it was damaged and is deleted.
  private static async Task<Stream?> OpenChecked(
      IFileSystem fs,
      string entry,
      Func<Stream, bool, CancellationToken, Task> check,
      CancellationToken cancellationToken) {
    Stream stream;
    try {
      stream = OpenShared(fs, entry);
    }
    catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
      return null;
    }

    string meta = entry + ".meta";
    try {
      bool unchanged = await ReadMeta(fs, meta, cancellationToken) is string recorded
          && recorded == await Sha256(stream, cancellationToken);
      stream.Position = 0;
      await check(stream, !unchanged, cancellationToken);
      stream.Position = 0;
      return stream;
    }
    catch (InvalidDataException ex) {
      RunTrace.Write("download", $"The cached {entry} is damaged: {ex.Message}");
      await stream.DisposeAsync();
      CliCache.TryDelete(fs, entry);
      CliCache.TryDelete(fs, meta);
      return null;
    }
    catch {
      await stream.DisposeAsync();
      throw;
    }
  }

  private static async Task<string> Sha256(Stream stream, CancellationToken ct) {
    stream.Position = 0;
    return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
  }

  /// The SHA-256 that the entry http-&lt;H&gt;.meta records; null without one.
  private static async Task<string?> ReadMeta(IFileSystem fs, string meta, CancellationToken ct) {
    try {
      if (!fs.File.Exists(meta)) {
        return null;
      }

      using JsonDocument json = JsonDocument.Parse(await fs.File.ReadAllBytesAsync(meta, ct));
      return json.RootElement.ValueKind == JsonValueKind.Object
          && json.RootElement.TryGetProperty("sha256", out JsonElement sha)
          && sha.ValueKind == JsonValueKind.String
          ? sha.GetString()
          : null;
    }
    catch (Exception ex) when (ex is JsonException || FileSystemHelpers.IsFileError(ex)) {
      return null;
    }
  }

  private async Task WriteMeta(IFileSystem fs, string key, string sha256) {
    string fetched = DateTimeOffset.UtcNow.ToString(
        "yyyy-MM-dd'T'HH:mm:ss.fffK", CultureInfo.InvariantCulture);
    try {
      await new CliCache(fs, _env.CacheDir).PutFileAsync(
          key + ".meta",
          Encoding.UTF8.GetBytes($"{{\"fetched\":\"{fetched}\",\"sha256\":\"{sha256}\"}}"));
    }
    catch (Exception ex) when (FileSystemHelpers.IsFileError(ex)) {
      // The entry serves without it.
      RunTrace.Write("download", $"Cannot write {key}.meta: {ex.Message}");
    }
  }

  private async Task<T> FromFirstAddress<T>(Url url, bool direct, Func<Url, Task<T>> attempt) {
    Uri? rewritten = !direct && _githubProxy.Length > 0
        && Uri.TryCreate(url.ToString(), UriKind.Absolute, out Uri? original)
        ? Config.Rewrite(_githubProxy, original)
        : null;
    if (rewritten is null) {
      return await attempt(url);
    }

    Url proxied = new(rewritten.AbsoluteUri);
    Exception proxyFailure;
    try {
      RunTrace.Write("download", $"Downloading {url} through GitHub proxy: {proxied}");
      return await attempt(proxied);
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      RunTrace.Write("download", $"Downloading from {proxied} failed, trying {url}: {ex.Message}");
      proxyFailure = ex;
    }

    try {
      return await attempt(url);
    }
    catch (Exception ex) when (ex is not OperationCanceledException) {
      throw new HttpRequestException(
          $"Could not download {url}, neither through the GitHub proxy ({proxied}) nor directly.",
          new AggregateException("Every download address failed.", proxyFailure, ex));
    }
  }

  private HttpClient NewClient() {
    OpenSsl.EnsureLoadable();
    return new HttpClient(_env.Transport, disposeHandler: false) {
      Timeout = TimeSpan.FromMinutes(30),
    };
  }

  private async Task<HttpResponseMessage> Send(
      HttpClient client,
      string address,
      CancellationToken cancellationToken,
      RangeHeaderValue? range = null,
      RangeConditionHeaderValue? unchanged = null) {
    using HttpRequestMessage request = new(HttpMethod.Get, address);
    if (!string.IsNullOrEmpty(_env.UserAgent)) {
      request.Headers.TryAddWithoutValidation("User-Agent", _env.UserAgent);
    }

    request.Headers.Range = range;
    request.Headers.IfRange = unchanged;
    try {
      return await client.SendAsync(
          request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }
    catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested) {
      throw new HttpRequestException(
          $"Could not download {address}: the server did not answer in time.", ex);
    }
  }

  private async Task<HttpResponseMessage> Get(
      HttpClient client, Url url, CancellationToken cancellationToken) {
    HttpResponseMessage response = await Send(client, url.ToString(), cancellationToken);
    if (!response.IsSuccessStatusCode) {
      using (response) {
        throw new HttpRequestException(
            $"The server answered HTTP {(int)response.StatusCode} to GET {url}.",
            null,
            response.StatusCode);
      }
    }

    return response;
  }

  private async Task<byte[]> FetchBytes(Url url) {
    using HttpClient client = NewClient();
    using HttpResponseMessage response = await Get(client, url, CancellationToken.None);
    using MemoryStream ms = new();
    await Whole(url, response, () => ms, CancellationToken.None);
    return ms.ToArray();
  }

  /// Downloads url to the file that create opens once the server has answered.
  private async Task FetchToFile(
      Url url, Func<Stream> create, CancellationToken cancellationToken) {
    using HttpClient client = NewClient();
    HttpResponseMessage response = await Get(client, url, cancellationToken);
    try {
      if (response.StatusCode == HttpStatusCode.OK
          && response.Content.Headers.ContentLength is long length && length >= SegmentedFrom
          && response.Headers.AcceptRanges.Contains("bytes", StringComparer.OrdinalIgnoreCase)
          && response.Content.Headers.ContentEncoding.Count == 0) {
        bool complete;
        await using (Stream file = create()) {
          complete = await Segmented(client, url, response, length, file, cancellationToken);
        }

        if (complete) {
          return;
        }

        RunTrace.Write("download", $"Downloading {url} again, whole");
        response.Dispose();
        response = await Get(client, url, cancellationToken);
      }

      Stream? whole = null;
      try {
        await Whole(url, response, () => whole = create(), cancellationToken);
      }
      finally {
        if (whole is not null) {
          await whole.DisposeAsync();
        }
      }
    }
    finally {
      response.Dispose();
    }
  }

  private async Task Whole(
      Url url, HttpResponseMessage response, Func<Stream> open, CancellationToken ct) {
    long? length = response.Content.Headers.ContentLength;
    DownloadProgress progress = new(_ui, url, length ?? 0);
    await progress.Start();
    try {
      await using Stream body = await response.Content.ReadAsStreamAsync(ct);
      Stream target = open();
      byte[] buffer = new byte[BufferSize];
      long received = 0;
      while (true) {
        int read = await ReadBody(url, body, buffer, received, ct);
        if (read == 0) {
          break;
        }

        await target.WriteAsync(buffer.AsMemory(0, read), ct);
        received += read;
        await progress.Add(read);
      }

      if (length is long expected && received != expected) {
        throw new HttpRequestException(
            $"The download of {url} broke off after {received} bytes of {expected}.");
      }
    }
    finally {
      await progress.End();
    }
  }

  private static async ValueTask<int> ReadBody(
      Url url, Stream body, Memory<byte> buffer, long received, CancellationToken ct) {
    try {
      return await body.ReadAsync(buffer, ct);
    }
    catch (IOException ex) {
      ct.ThrowIfCancellationRequested();
      throw new HttpRequestException(
          $"The download of {url} broke off after {received} bytes.", ex);
    }
  }

  /// Downloads the body whose response is first: its beginning from first, the rest in ranges
  /// requested at once. False when a range failed or was not given as asked.
  private async Task<bool> Segmented(
      HttpClient client,
      Url url,
      HttpResponseMessage first,
      long length,
      Stream file,
      CancellationToken ct) {
    RunTrace.Write("download", $"Downloading {url} ({length} bytes) as {Segments} ranges at once");
    string located = first.RequestMessage?.RequestUri?.AbsoluteUri ?? url.ToString();
    RangeConditionHeaderValue? unchanged =
        first.Headers.ETag is { IsWeak: false } etag ? new(etag) : null;
    long size = (length + Segments - 1) / Segments;
    Lock gate = new();
    file.SetLength(length);

    DownloadProgress progress = new(_ui, url, length);
    await progress.Start();
    using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(ct);

    async Task<bool> Copy(HttpResponseMessage response, long from, long to) {
      await using Stream body = await response.Content.ReadAsStreamAsync(stop.Token);
      byte[] buffer = new byte[BufferSize];
      long at = from;
      while (at <= to) {
        int read = await body.ReadAsync(
            buffer.AsMemory(0, (int)Math.Min(buffer.Length, to + 1 - at)), stop.Token);
        if (read == 0) {
          RunTrace.Write("download", $"The bytes {from}-{to} of {located} broke off at {at}");
          return false;
        }

        try {
          lock (gate) {
            file.Position = at;
            file.Write(buffer, 0, read);
          }
        }
        catch (IOException ex) {
          throw new WriteFailedException(ex);
        }

        at += read;
        await progress.Add(read);
      }

      return true;
    }

    async Task<bool> Range(int i) {
      long from = i * size;
      long to = Math.Min(length, from + size) - 1;
      if (i == 0) {
        try {
          return await Copy(first, from, to);
        }
        finally {
          first.Dispose();
        }
      }

      using HttpResponseMessage response = await Send(
          client, located, stop.Token, new RangeHeaderValue(from, to), unchanged);
      ContentRangeHeaderValue? given = response.Content.Headers.ContentRange;
      if (response.StatusCode != HttpStatusCode.PartialContent || given?.From != from
          || given.To != to || (given.Length is { } all && all != length)) {
        RunTrace.Write("download", $"{located} did not give the bytes {from}-{to} as asked"
            + $" (HTTP {(int)response.StatusCode}, {given})");
        return false;
      }

      return await Copy(response, from, to);
    }

    async Task<bool> Attempt(int i) {
      bool complete = false;
      try {
        complete = await Range(i);
      }
      catch (Exception ex) when (ex is HttpRequestException or IOException
          or OperationCanceledException) {
        RunTrace.Write("download", $"Range {i} of {located} failed: {ex.GetType().Name}:"
            + $" {ex.Message}");
      }
      finally {
        if (!complete) {
          await stop.CancelAsync();
        }
      }

      return complete;
    }

    try {
      bool[] done = await Task.WhenAll(Enumerable.Range(0, Segments)
          .Select(i => Task.Run(() => Attempt(i), CancellationToken.None)));
      ct.ThrowIfCancellationRequested();
      return done.All(ok => ok);
    }
    catch (WriteFailedException ex) {
      ExceptionDispatchInfo.Throw(ex.InnerException!);
      throw;
    }
    finally {
      await progress.End();
    }
  }

  /// A failure to write the file, which downloading again would not mend.
  private sealed class WriteFailedException(IOException inner) : Exception(inner.Message, inner);

  /// The progress bar of one download, reported at most every Interval and in order.
  private sealed class DownloadProgress(IUserInteraction ui, Url url, long total) {
    private static readonly TimeSpan s_interval = TimeSpan.FromMilliseconds(100);

    private readonly string _id = $"download-{Interlocked.Increment(ref s_downloads)}";
    private readonly string _message = $"Downloading {url}";
    private long _received;
    private long _reported = Stopwatch.GetTimestamp();
    private int _busy;

    public Task Start() => Report(false);

    public Task Add(int bytes) {
      Interlocked.Add(ref _received, bytes);
      long last = Interlocked.Read(ref _reported);
      long now = Stopwatch.GetTimestamp();
      if (Stopwatch.GetElapsedTime(last, now) < s_interval
          || Interlocked.CompareExchange(ref _busy, 1, 0) != 0) {
        return Task.CompletedTask;
      }

      Interlocked.Exchange(ref _reported, now);
      return ReportAndRelease();
    }

    public Task End() => Report(true);

    private async Task ReportAndRelease() {
      try {
        await Report(false);
      }
      finally {
        Volatile.Write(ref _busy, 0);
      }
    }

    private Task Report(bool done) => ui.ReportProgress(
        new Progress(
            _id, ProgressStage.Download, null, ProgressUnit.Bytes,
            Interlocked.Read(ref _received), total, done),
        _message);
  }
}

internal static class FileSystemHelpers {
  public static bool IsFileError(Exception ex) =>
      ex is IOException or UnauthorizedAccessException;

  public static Exception WrapFileError(string message, Exception inner) => inner switch {
    UnauthorizedAccessException => new UnauthorizedAccessException(message, inner),
    _ => new IOException(message, inner),
  };
}
