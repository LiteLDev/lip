using System.IO.Abstractions;
using System.Net;
using Flurl;
using Flurl.Http;
using Lip.Sdk.Git;
using Lip.Sdk.Host;

namespace Lip.Sdk.Infrastructure;

/// Downloads the body of a successful response to an HTTPS GET of a URL, following redirects
/// (protocol/lip-package.7.scd, "URLs", protocol/lip-userspace.7.scd, "Cache"). A request to GitHub is
/// sent through github_proxy first when one is set, then directly when that fails
/// (protocol/config.toml.5.scd, "User configuration"), so that every download of lip honours it.
///
/// validate, when given, checks what an address gave, named by the URL it was downloaded from,
/// and throws when it is not what was asked for (e.g. a proxy's error page, or a file whose
/// SHA-256 differs): the next address is then tried, as when the request fails.
internal interface IFileDownloader {
  /// Downloads url to the file destination, which each address writes over.
  Task DownloadFile(Url url, IFileInfo destination, Action<Url>? validate = null);

  /// Downloads url into memory. direct: the request is sent to url only, never through
  /// github_proxy.
  Task<byte[]> Download(Url url, Action<byte[], Url>? validate = null, bool direct = false);
}

/// Failures of the network or of the server are HttpRequestExceptions naming the URL, with the
/// HTTP status code when the server answered; failures of writing the file are IOExceptions or
/// UnauthorizedAccessExceptions naming the file. With one address, its failure is thrown as it
/// is; with the proxy and GitHub, an HttpRequestException naming both, with both failures.
///
/// githubProxy: the value of github_proxy as a URL; null when it is not set or empty.
///
/// A body of at least segmentedFrom bytes from a server that accepts byte ranges is downloaded
/// as Segments ranges at once, each over a connection of its own, since servers such as that of
/// GitHub releases send each connection far slower than they send several; when a range is not
/// given as asked, the body is downloaded again whole.
internal class FileDownloader(
    IUserInteraction userInteraction,
    Url? githubProxy = null,
    IEnvironment? environment = null,
    long segmentedFrom = 8 << 20)
    : IFileDownloader {
  /// How many ranges a large body is downloaded as.
  public const int Segments = 8;

  /// How many connections beyond the first of each download the process opens for ranges.
  public const int ExtraConnections = 16;

  private static readonly SemaphoreSlim s_extra = new(ExtraConnections);

  private readonly IUserInteraction _userInteraction = userInteraction;
  private readonly Url? _githubProxy = githubProxy;
  private readonly IEnvironment? _environment = environment;
  private readonly long _segmentedFrom = segmentedFrom;

  // The number of downloads started in the process, which names the bar of each.
  private static long s_downloads;

  public async Task DownloadFile(Url url, IFileInfo destination, Action<Url>? validate = null) {
    await FromFirstAddress(url, direct: false, async address => {
      RunTrace.Write("download", $"Downloading {address} to {destination.FullName}");
      await Download(
          address,
          () => {
            try {
              return destination.Create();
            }
            catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
              throw FileSystemExtensions.WrapFileError(
                  $"Could not create the file {destination.FullName} to save the download of"
                  + $" {address} in.", ex);
            }
          },
          disposeDestination: true,
          destination.FullName);
      destination.Refresh();
      validate?.Invoke(address);
      return true;
    });
  }

  public async Task<byte[]> Download(
      Url url, Action<byte[], Url>? validate = null, bool direct = false) {
    return await FromFirstAddress(url, direct, async address => {
      RunTrace.Write("download", $"Downloading {address} into memory");
      using MemoryStream stream = new();
      await Download(address, () => stream, disposeDestination: false, "memory");
      byte[] content = stream.ToArray();
      validate?.Invoke(content, address);
      return content;
    });
  }

  /// The result of attempt for the first address of url for which it succeeds: through the
  /// GitHub proxy, when it applies and direct is false, then url itself.
  private async Task<T> FromFirstAddress<T>(Url url, bool direct, Func<Url, Task<T>> attempt) {
    Url? proxied = direct || HttpRetry.SkipProxy
        ? null
        : Config.GithubProxyHelper.Rewrite(_githubProxy, url);
    if (proxied is null) {
      return await attempt(url);
    }

    Exception proxyFailure;
    try {
      RunTrace.Write("download", $"Downloading {url} through the GitHub proxy: {proxied}");
      return await attempt(proxied);
    }
    catch (Exception ex) when (IsFailureOfAddress(ex)) {
      HttpRetry.ProxyFailed(ex);
      RunTrace.Write("download", $"Downloading from {proxied} failed, trying {url}:"
          + $" {ex.GetType().Name}: {ex.Message}");
      proxyFailure = HasUriFormatCause(ex)
          ? new HttpRequestException(
              $"The configured GitHub proxy does not give a valid URL ({proxied}).", ex)
          : ex;
    }

    try {
      return await attempt(url);
    }
    catch (Exception ex) when (IsFailureOfAddress(ex)) {
      throw new HttpRequestException(
          $"Could not download {url}, neither through the GitHub proxy ({proxied}) nor"
          + " directly.",
          new AggregateException("Every download address failed.", proxyFailure, ex));
    }
  }

  /// Whether ex is a failure of one address, after which the next one is tried: anything but
  /// cancellation and bugs.
  private static bool IsFailureOfAddress(Exception ex) =>
      ex is not (OperationCanceledException or ArgumentNullException or InvalidCastException
          or NullReferenceException);

  private static bool HasUriFormatCause(Exception ex) {
    for (Exception? current = ex; current is not null; current = current.InnerException) {
      if (current is UriFormatException) {
        return true;
      }
    }
    return false;
  }

  /// Downloads the body of url to the stream that open gives once the response has arrived,
  /// naming it destinationName in messages.
  private async Task Download(
      Url url, Func<Stream> open, bool disposeDestination, string destinationName) {
    CancellationToken cancellationToken = OperationScope.Token;
    IFlurlResponse response = await Get(url, cancellationToken: cancellationToken);
    try {

      long? length = response.ResponseMessage.Content.Headers.ContentLength;
      if (length >= _segmentedFrom && length >= Segments
          && (disposeDestination || length <= Array.MaxLength)
          && response.ResponseMessage.Headers.AcceptRanges.Contains("bytes")
          && TakeConnections() is > 0 and var extra) {
        bool whole;
        try {
          Url located = response.ResponseMessage.RequestMessage?.RequestUri is { } uri
              ? new Url(uri)
              : url;
          whole = await DownloadSegmented(
              url, located, length.Value, extra + 1, open, disposeDestination, destinationName,
              cancellationToken);
        }
        finally {
          s_extra.Release(extra);
        }

        if (whole) {
          return;
        }

        response.Dispose();
        response = await Get(url, cancellationToken: cancellationToken);
      }

      long total = 0;
      await WithProgress(url, length ?? 0, async progress => {
        await using Stream body = await response.GetStreamAsync();
        Stream file = open();
        try {
          byte[] buffer = new byte[81920];
          while (true) {
            int read;
            try {
              read = await body.ReadAsync(buffer, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException) {
              throw new HttpRequestException(
                  $"The download of {url} broke off after {total} bytes"
                  + (length > 0 ? $" of {length}" : "")
                  + ". Check your network connection and try again.", ex);
            }

            if (read == 0) {
              break;
            }

            try {
              await file.WriteAsync(buffer.AsMemory(0, read));
            }
            catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
              throw FileSystemExtensions.WrapFileError(
                  $"Could not write the download of {url} to {destinationName}.", ex);
            }

            total += read;
            await progress(total);
          }
        }
        finally {
          if (disposeDestination) {
            await file.DisposeAsync();
          }
        }
      });

      RunTrace.Write("download", $"Downloaded {total} bytes from {url}");
    }
    finally {
      response.Dispose();
    }
  }

  /// Runs a download of url, of length bytes (0: unknown), reporting its progress (lip-sdk(3),
  /// "Progress") as one bar of the stage download: action reports the bytes received so far, and
  /// the bar is done when action ends, whether it completed or failed.
  private async Task WithProgress(Url url, long length, Func<Func<long, Task>, Task> action) {
    string id = $"download-{Interlocked.Increment(ref s_downloads)}";
    string message = $"Downloading {url}";
    long received = 0;
    await Report(
        new Progress(id, ProgressStage.Download, null, ProgressUnit.Bytes, 0, length, false), message);
    try {
      await action(current => {
        // Ranges downloaded at once report out of order: the bar shows the most received.
        long seen = Interlocked.Read(ref received);
        while (current > seen) {
          long before = Interlocked.CompareExchange(ref received, current, seen);
          if (before == seen) {
            break;
          }

          seen = before;
        }

        long shown = Math.Max(current, seen);
        return Report(
            new Progress(id, ProgressStage.Download, null, ProgressUnit.Bytes, shown, length, false),
            message);
      });
    }
    finally {
      await Report(
          new Progress(
              id, ProgressStage.Download, null, ProgressUnit.Bytes, Interlocked.Read(ref received),
              length, true),
          message);
    }
  }

  /// Reports progress; a failure of the host to show it is not one of the download.
  private async Task Report(Progress progress, string message) {
    try {
      await _userInteraction.ReportProgress(progress, message);
    }
    catch (Exception ex) {
      RunTrace.Write("progress", $"cannot report '{message}': {ex.Message}");
    }
  }

  /// The response to a GET of url, once its headers have arrived. Throws HttpRequestException
  /// when it fails or its status is not 2xx.
  private async Task<IFlurlResponse> Get(
      Url url, string? range = null, CancellationToken cancellationToken = default) {
    IFlurlResponse response;
    try {
      response = await HttpRetry.Send(() => {
        IFlurlRequest request = HostEnvironment.Request(url, _environment).AllowAnyHttpStatus();
        if (range is not null) {
          // Over HTTP/1.1, so that each range has a connection of its own: the ranges of one
          // HTTP/2 connection share what the server sends that connection (Host.HostEnvironment.ConfigureHttp).
          request = request.WithHeader("Range", range)
              .WithSettings(settings => settings.HttpVersion = "1.1");
        }

        return request.GetAsync(HttpCompletionOption.ResponseHeadersRead, cancellationToken);
      }, cancellationToken);
    }
    catch (Exception ex) when (cancellationToken.IsCancellationRequested
        && ex is FlurlHttpException or OperationCanceledException) {
      throw new OperationCanceledException($"The download of {url} was cancelled.", ex,
          cancellationToken);
    }
    catch (FlurlHttpTimeoutException ex) {
      throw new HttpRequestException(
          $"Could not download {url}: the server did not answer in time.", ex);
    }
    catch (FlurlHttpException ex) {
      throw new HttpRequestException(
          $"Could not download {url}: the connection to the server failed.", ex);
    }

    if (response.StatusCode is < 200 or >= 300) {
      using (response) {
        throw new HttpRequestException(
            DescribeStatus(url, response), null, (HttpStatusCode)response.StatusCode);
      }
    }

    return response;
  }

  /// Takes as many extra connections as are free, up to what Segments ranges need.
  private static int TakeConnections() {
    int taken = 0;
    while (taken < Segments - 1 && s_extra.Wait(0)) {
      taken++;
    }

    return taken;
  }

  /// Downloads the body of url, of length bytes, from located (where url redirected to) as
  /// Segments ranges, connections of them at once, each written at its offset in the stream that
  /// open gives; false when a range is not given as asked, or fails.
  private async Task<bool> DownloadSegmented(
      Url url, Url located, long length, int connections, Func<Stream> open,
      bool disposeDestination, string destinationName, CancellationToken cancellationToken) {
    RunTrace.Write("download", $"Downloading {url} ({length} bytes) as {Segments} ranges,"
        + $" {connections} at once");
    long size = (length + Segments - 1) / Segments;
    long total = 0;
    bool whole = false;
    Stream file = open();
    try {
      try {
        file.SetLength(length);
      }
      catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
        throw FileSystemExtensions.WrapFileError(
            $"Could not write the download of {url} to {destinationName}.", ex);
      }

      using SemaphoreSlim writing = new(1);
      using SemaphoreSlim slots = new(connections);
      Exception? writeFailure = null;

      async Task WriteAt(ReadOnlyMemory<byte> bytes, long at) {
        try {
          await writing.WaitAsync(CancellationToken.None);
          try {
            file.Position = at;
            await file.WriteAsync(bytes, CancellationToken.None);
          }
          finally {
            writing.Release();
          }
        }
        catch (Exception ex) when (FileSystemExtensions.IsFileError(ex)) {
          Interlocked.CompareExchange(ref writeFailure, FileSystemExtensions.WrapFileError(
              $"Could not write the download of {url} to {destinationName}.", ex), null);
          throw;
        }
      }

      await WithProgress(url, length, async progress => {
        using CancellationTokenSource failed =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        async Task<bool> Range(int i) {
          long from = i * size;
          long to = Math.Min(length, from + size) - 1;
          if (from > to) {
            return true;
          }

          byte[] buffer = new byte[81920];
          try {
            await slots.WaitAsync(failed.Token);
          }
          catch (OperationCanceledException) {
            return false;
          }

          try {
            using IFlurlResponse response = await Get(located, $"bytes={from}-{to}", failed.Token);
            System.Net.Http.Headers.ContentRangeHeaderValue? given =
                response.ResponseMessage.Content.Headers.ContentRange;
            if (response.StatusCode != 206 || given?.From != from || given.To != to
                || given.Length is { } all && all != length) {
              RunTrace.Write("download", $"{located} did not give the bytes {from}-{to} as asked"
                  + $" (HTTP {response.StatusCode}, {given})");
              return false;
            }

            await using Stream stream = await response.GetStreamAsync();
            long at = from;
            while (at <= to) {
              int read = await stream.ReadAsync(
                  buffer.AsMemory(0, (int)Math.Min(buffer.Length, to + 1 - at)), failed.Token);
              if (read == 0) {
                RunTrace.Write("download", $"The bytes {from}-{to} of {located} broke off at {at}");
                return false;
              }

              await WriteAt(buffer.AsMemory(0, read), at);
              at += read;
              await progress(Interlocked.Add(ref total, read));
            }

            return true;
          }
          catch (Exception ex) when (ex is HttpRequestException or IOException
              or UnauthorizedAccessException or OperationCanceledException) {
            RunTrace.Write("download", $"The bytes {from}-{to} of {located} failed:"
                + $" {ex.GetType().Name}: {ex.Message}");
            return false;
          }
          finally {
            slots.Release();
          }
        }

        // The first range that fails stops the others.
        bool[] complete = await Task.WhenAll(Enumerable.Range(0, Segments).Select(async i => {
          bool ok = await Range(i);
          if (!ok) {
            await failed.CancelAsync();
          }

          return ok;
        }));
        whole = complete.All(ok => ok);
        cancellationToken.ThrowIfCancellationRequested();
      });

      if (writeFailure is not null) {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(writeFailure);
      }
    }
    finally {
      if (disposeDestination) {
        await file.DisposeAsync();
      } else if (!whole) {
        file.SetLength(0);
      }
    }

    RunTrace.Write("download", whole
        ? $"Downloaded {length} bytes from {url}"
        : $"Downloading {url} again, whole");
    return whole;
  }

  /// The message for a response of a status other than 2xx: the URL, the status, and what the
  /// status means for the user.
  private static string DescribeStatus(Url url, IFlurlResponse response) {
    int status = response.StatusCode;
    string reason = response.ResponseMessage.ReasonPhrase is { Length: > 0 } phrase
        ? $" ({phrase})"
        : "";
    string message = $"Could not download {url}: the server answered HTTP {status}{reason}.";
    return status switch {
      // What to check is said by the hint the CLI shows for these status codes.
      401 or 404 when IsGitHub(url) && url.Path.Contains(
          "/releases/download/", StringComparison.Ordinal) => message + " GitHub answers this way"
          + " when the release has no such file, or when the repository is private.",
      401 or 404 when IsGitHub(url) => message + " GitHub answers this way when the repository"
          + " or the file does not exist, or when the repository is private.",
      401 => message + " The server does not allow lip to download this file.",
      403 => message,
      404 or 410 => message + " The file does not exist there. Check the URL, or the package"
          + " name and version that lead to it.",
      429 => message + " Too many requests were sent. Wait a while and try again.",
      >= 500 => message + " The server had a problem. Try again later.",
      _ => message,
    };
  }

  private static bool IsGitHub(Url url) =>
      Config.GithubProxyHelper.IsGithub(url)
      || url.Path.Contains("github.com/", StringComparison.OrdinalIgnoreCase);
}
