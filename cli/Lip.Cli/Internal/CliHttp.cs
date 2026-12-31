using System.IO.Abstractions;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Flurl;
using Flurl.Http;
using Lip.Cli.Infrastructure;
using Lip.Sdk.Host;

namespace Lip.Cli.Internal;

/// Routes CLI app-side HTTP requests (Catalog, CurseForge, ConfigSchema) through
/// IEnvironment.Transport with User-Agent and RunTrace logging.
internal static class CliHttp {
  private static readonly ConditionalWeakTable<HttpMessageHandler, FlurlClient> s_clients = new();

  public static IFlurlRequest Request(Url url, IEnvironment environment) {
    IFlurlRequest request = Flurl.Http.Testing.HttpTest.Current is not null
        ? new FlurlRequest(url)
        : s_clients.GetValue(environment.Transport, CreateClient).Request(url);
    if (!string.IsNullOrEmpty(environment.UserAgent)) {
      request = request.WithHeader("User-Agent", environment.UserAgent);
    }

    return request;
  }

  private static FlurlClient CreateClient(HttpMessageHandler handler) {
    HttpClient httpClient = new(handler, disposeHandler: false) {
      Timeout = Timeout.InfiniteTimeSpan,
    };
    FlurlClient client = new(httpClient);
    client.Settings.HttpVersion = "2.0";
    client.BeforeCall(call =>
        RunTrace.Write("http", $"{call.Request.Verb} {call.Request.Url}"));
    client.OnError(call => RunTrace.Write("http",
        $"{call.Request.Verb} {call.Request.Url} failed:"
        + $" {call.Exception?.GetType().Name}: {call.Exception?.Message}"));
    client.AfterCall(call => {
      if (call.Exception is null) {
        RunTrace.Write("http", $"{call.Request.Verb} {call.Request.Url}"
            + $" -> {call.Response?.StatusCode}"
            + $" in {call.Duration?.TotalMilliseconds:0} ms"
            + $" over HTTP/{call.Response?.ResponseMessage.Version}");
      }
    });
    return client;
  }
}

/// Simple on-disk HTTP cache under IEnvironment.CacheDir (protocol/lip-userspace.7.scd, "Cache").
internal sealed class CliCache(IFileSystem fs, string cacheDir) {
  private readonly IFileSystem _fs = fs;
  private readonly string _cacheDir = cacheDir;

  public static string HttpKey(string url) =>
      "http-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)));

  public static string HttpMetaKey(string url) => HttpKey(url) + ".meta";

  /// A path for a &lt;N&gt;.tmp file in cacheDir that no other process uses.
  public static string TemporaryPath(IFileSystem fs, string cacheDir) =>
      fs.Path.Join(cacheDir, $"{Guid.NewGuid():N}.tmp");

  public static void TryDelete(IFileSystem fs, string path) {
    try {
      if (fs.File.Exists(path)) {
        fs.File.Delete(path);
      }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
    }
  }

  public Task<IFileInfo?> TryGetFileAsync(string key) {
    string path = _fs.Path.Join(_cacheDir, key);
    return Task.FromResult<IFileInfo?>(_fs.File.Exists(path) ? _fs.FileInfo.New(path) : null);
  }

  public async Task PutFileAsync(string key, byte[] content) {
    _fs.Directory.CreateDirectory(_cacheDir);
    string target = _fs.Path.Join(_cacheDir, key);
    string temp = _fs.Path.Join(_cacheDir, $"{Guid.NewGuid():N}.tmp");
    try {
      await _fs.File.WriteAllBytesAsync(temp, content);
      _fs.File.Move(temp, target, overwrite: true);
    }
    catch {
      try {
        if (_fs.File.Exists(temp)) {
          _fs.File.Delete(temp);
        }
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      }

      throw;
    }
  }
}
