using System.Runtime.CompilerServices;
using Flurl;
using Flurl.Http;
using Lip.Sdk.Infrastructure;

namespace Lip.Sdk.Host;

/// Internal ambient environment holder and per-environment FlurlClient cache routing every SDK
/// HTTP request through IEnvironment.Transport (prot/lip-sdk.3.scd, "Host interfaces").
internal static class HostEnvironment {
  private static readonly AsyncLocal<IEnvironment?> s_current = new();
  private static readonly ConditionalWeakTable<HttpMessageHandler, FlurlClient> s_clients = new();
  private static readonly ConditionalWeakTable<IEnvironment, string> s_curseForgeApiKeys = new();

  public static IEnvironment? Default { get; set; }

  public static IEnvironment Current => s_current.Value ?? Default
      ?? throw new InvalidOperationException(
          "The host of the lip SDK has given no environment.");

  public static IEnvironment? TryCurrent => s_current.Value ?? Default;

  public static void Use(IEnvironment environment) => s_current.Value = environment;

  public static void SetCurseForgeApiKey(IEnvironment environment, string apiKey) {
    s_curseForgeApiKeys.AddOrUpdate(environment, apiKey ?? "");
  }

  public static string GetCurseForgeApiKey(IEnvironment? environment = null) {
    IEnvironment? env = environment ?? TryCurrent;
    return env is not null && s_curseForgeApiKeys.TryGetValue(env, out string? key) ? key : "";
  }

  /// Creates an IFlurlRequest backed by environment.Transport with tracing and HTTP/2.
  public static IFlurlRequest Request(Url url, IEnvironment? environment = null) {
    IEnvironment env = environment ?? Current;
    IFlurlRequest request = Flurl.Http.Testing.HttpTest.Current is not null
        ? new FlurlRequest(url)
        : s_clients.GetValue(env.Transport, CreateClient).Request(url);
    if (!string.IsNullOrEmpty(env.UserAgent)) {
      request = request.WithHeader("User-Agent", env.UserAgent);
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

  /// A reporter that discards everything.
  public static readonly IReporter NullReporter = new SilentReporter();

  private sealed class SilentReporter : IReporter {
    public void Info(string message) { }
    public void Success(string message) { }
    public void Warning(string message) { }
    public void Error(string message) { }
    public void Progress(Progress record) { }
  }
}
