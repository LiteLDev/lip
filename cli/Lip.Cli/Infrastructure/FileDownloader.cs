using System.IO.Abstractions;
using System.Net;
using Flurl;
using Lip.Cli.Host;
using Lip.Sdk.Config;
using Lip.Sdk.Host;

namespace Lip.Cli.Infrastructure;

/// Host-local HTTP file downloader for CLI-only downloads (BDS server zip, Wine/VC++ runtime,
/// self-update archives), routing through IEnvironment.Transport and Config.Rewrite.
public interface IFileDownloader {
  Task DownloadFile(Url url, IFileInfo destination, Action<Url>? validate = null);

  Task<byte[]> Download(Url url, Action<byte[], Url>? validate = null, bool direct = false);
}

public sealed class FileDownloader(
    IUserInteraction userInteraction,
    string? githubProxy = null,
    IEnvironment? environment = null) : IFileDownloader {
  private static long s_downloads;

  private readonly IUserInteraction _ui = userInteraction;
  private readonly string _githubProxy = githubProxy ?? "";
  private readonly IEnvironment _env = environment ?? Invocation.Current.Environment;

  public async Task DownloadFile(Url url, IFileInfo destination, Action<Url>? validate = null) {
    await FromFirstAddress(url, direct: false, async address => {
      RunTrace.Write("download", $"Downloading {address} to {destination.FullName}");
      byte[] data = await FetchBytes(address);
      await destination.FileSystem.File.WriteAllBytesAsync(destination.FullName, data);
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

  private async Task<byte[]> FetchBytes(Url url) {
    OpenSsl.EnsureLoadable();
    using HttpClient client = new(_env.Transport, disposeHandler: false) {
      Timeout = TimeSpan.FromMinutes(30),
    };
    using HttpRequestMessage request = new(HttpMethod.Get, url.ToString());
    if (!string.IsNullOrEmpty(_env.UserAgent)) {
      request.Headers.TryAddWithoutValidation("User-Agent", _env.UserAgent);
    }

    using HttpResponseMessage response = await client.SendAsync(
        request, HttpCompletionOption.ResponseHeadersRead);
    if (!response.IsSuccessStatusCode) {
      throw new HttpRequestException(
          $"The server answered HTTP {(int)response.StatusCode} to GET {url}.",
          null,
          response.StatusCode);
    }

    long total = response.Content.Headers.ContentLength ?? 0;
    string id = $"download-{Interlocked.Increment(ref s_downloads)}";
    string msg = $"Downloading {url}";
    await _ui.ReportProgress(
        new Progress(id, ProgressStage.Download, null, ProgressUnit.Bytes, 0, total, false), msg);
    long received = 0;
    try {
      await using Stream body = await response.Content.ReadAsStreamAsync();
      using MemoryStream ms = new();
      byte[] buffer = new byte[81920];
      while (true) {
        int read = await body.ReadAsync(buffer);
        if (read == 0) {
          break;
        }

        ms.Write(buffer, 0, read);
        received += read;
        await _ui.ReportProgress(
            new Progress(id, ProgressStage.Download, null, ProgressUnit.Bytes, received, total, false),
            msg);
      }

      return ms.ToArray();
    }
    finally {
      await _ui.ReportProgress(
          new Progress(id, ProgressStage.Download, null, ProgressUnit.Bytes, received, total, true),
          msg);
    }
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
