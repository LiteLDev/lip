using Flurl.Http;
using Lip.Sdk.Infrastructure;

namespace Lip.Sdk.Host;

/// The environment (IEnvironment) that the SDK reads for the work that runs: the one that Use
/// made current for the calling asynchronous flow, otherwise Default. A host that carries out the
/// commands of several users side by side in one process, as the daemon of lip does
/// (prot/lip-daemon.1.scd), makes the environment of each current for its work.
public static class HostEnvironment {
  private static readonly AsyncLocal<IEnvironment?> s_current = new();

  /// The environment of the process: the host sets it before it calls the SDK.
  public static IEnvironment? Default { get; set; }

  /// The current environment. Throws InvalidOperationException when the host has given none.
  public static IEnvironment Current => s_current.Value ?? Default
      ?? throw new InvalidOperationException(
          "The host of the lip SDK has given no environment: set HostEnvironment.Default, or"
          + " call HostEnvironment.Use, before calling the SDK.");

  /// Makes environment the current one for the rest of the calling asynchronous flow.
  public static void Use(IEnvironment environment) => s_current.Value = environment;

  /// Configures every HTTP request made through Flurl: it is traced (RunTrace) with its method,
  /// URL, status and duration, or the error it failed with; it goes through HostProxy, or through
  /// the handler of the environment when it has one; and it asks for HTTP/2, falling back to
  /// HTTP/1.1 where the server or proxy does not offer it, so that concurrent requests to one
  /// host share a connection instead of each opening its own. beforeCall, when given, is called
  /// before each request, after it is traced.
  public static void ConfigureHttp(IEnvironment environment, Action? beforeCall = null) {
    HttpMessageHandler? handler = environment.HttpHandler;
    FlurlHttp.Clients.WithDefaults(builder => {
      builder.WithSettings(settings => settings.HttpVersion = "2.0");
      if (handler is not null) {
        builder.AddMiddleware(() => new Transport(handler));
      } else {
        builder.ConfigureInnerHandler(inner => {
          inner.Proxy = HostProxy.Instance;
          inner.UseProxy = true;
        });
      }

      builder
          .BeforeCall(call => {
            RunTrace.Write("http", $"{call.Request.Verb} {call.Request.Url}");
            beforeCall?.Invoke();
          })
          .OnError(call => RunTrace.Write("http", $"{call.Request.Verb} {call.Request.Url} failed:"
              + $" {call.Exception?.GetType().Name}: {call.Exception?.Message}"))
          .AfterCall(call => {
            if (call.Exception is null) {
              RunTrace.Write("http", $"{call.Request.Verb} {call.Request.Url}"
                  + $" -> {call.Response?.StatusCode}"
                  + $" in {call.Duration?.TotalMilliseconds:0} ms"
                  + $" over HTTP/{call.Response?.ResponseMessage.Version}");
            }
          });
    });
  }

  // Sends the requests through the handler of the environment instead of the handler of .NET.
  private sealed class Transport(HttpMessageHandler handler) : DelegatingHandler {
    private readonly HttpMessageInvoker _invoker = new(handler, disposeHandler: false);

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) =>
        _invoker.SendAsync(request, cancellationToken);

    protected override void Dispose(bool disposing) {
      if (disposing) {
        _invoker.Dispose();
      }

      base.Dispose(disposing);
    }
  }
}
