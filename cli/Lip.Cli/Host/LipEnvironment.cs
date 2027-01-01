using System.Globalization;
using System.Net;
using System.Text;

namespace Lip.Cli.Host;

/// What lip reads of the system for an invocation: its directories (LipDirectories,
/// protocol/lip-userspace.7.scd, "Directories"); the time zone of the system and, on Windows, the
/// display language and the format locale of the user, elsewhere LC_ALL, LC_MESSAGES and LANG of
/// the invocation (protocol/config.toml.5.scd, "Region"); and the proxies that the environment
/// variables of the invocation and the system name, which Transport follows.
public sealed class LipEnvironment(Invocation invocation) {
  /// The automatic proxy (protocol/config.toml.5.scd, "User configuration").
  private const string _automaticGithubProxy = "https://gh-proxy.org/https://github.com";

  /// The variables that decide the proxy of an invocation (protocol/lip.1.scd, ENVIRONMENT).
  private static readonly string[] s_proxyVariables = [
    "http_proxy", "HTTP_PROXY", "https_proxy", "HTTPS_PROXY", "all_proxy", "ALL_PROXY",
    "no_proxy", "NO_PROXY", "GATEWAY_INTERFACE",
  ];

  private const int MaxTransports = 16;

  // The transports of the process by the proxy settings they were made for, so that the
  // commands of a daemon reuse connections without using the proxy of another client.
  private static readonly Dictionary<string, HttpMessageHandler> s_transports =
      new(StringComparer.Ordinal);

  private readonly Invocation _invocation = invocation;
  private HttpMessageHandler? _transport;
  private HostEnvironment? _forSdk;

  /// What the SDK knows of the system.
  public HostEnvironment ForSdk => LazyInitializer.EnsureInitialized(
      ref _forSdk, () => new HostEnvironment("lip", "lip", CacheDir, Transport));

  public string CacheDir => LipDirectories.CacheOf(_invocation);

  public string TimeZone {
    get {
#if DEBUG
      switch (_invocation.GetEnvironmentVariable("LIP_TEST_MAINLAND_CHINA")) {
        case "1":
          return "Asia/Shanghai";
        case "0":
          return "UTC";
      }
#endif
      try {
        return TimeZoneInfo.Local.Id;
      }
      catch (Exception ex) when (ex is InvalidTimeZoneException or TimeZoneNotFoundException) {
        return "";
      }
    }
  }

  public IReadOnlyList<string> Locales {
    get {
#if DEBUG
      switch (_invocation.GetEnvironmentVariable("LIP_TEST_MAINLAND_CHINA")) {
        case "1":
          return ["zh_CN.UTF-8"];
        case "0":
          return ["en_US.UTF-8"];
      }
#endif
      return OperatingSystem.IsWindows()
          ? [CultureInfo.CurrentUICulture.Name, CultureInfo.CurrentCulture.Name]
          : [
            .. ((string[])["LC_ALL", "LC_MESSAGES", "LANG"])
                .Select(_invocation.GetEnvironmentVariable)
                .OfType<string>(),
          ];
    }
  }

  public HttpMessageHandler Transport =>
      LazyInitializer.EnsureInitialized(ref _transport, SharedTransport);

  /// The proxy of the system, as .NET reads it for the process, with its credentials as the user
  /// information of its URL.
  private static Uri? SystemProxyFor(Uri url) {
    IWebProxy system = HttpClient.DefaultProxy;
    if (system.IsBypassed(url) || system.GetProxy(url) is not Uri proxy || proxy == url) {
      return null;
    }

    if (proxy.UserInfo.Length == 0
        && system.Credentials?.GetCredential(proxy, "Basic") is NetworkCredential credential
        && credential.UserName.Length > 0) {
      proxy = new UriBuilder(proxy) {
        UserName = Uri.EscapeDataString(credential.UserName),
        Password = Uri.EscapeDataString(credential.Password),
      }.Uri;
    }

    return proxy;
  }

  private HttpMessageHandler SharedTransport() {
    Dictionary<string, string> settings = new(StringComparer.Ordinal);
    StringBuilder key = new();
    foreach (string name in s_proxyVariables) {
      string? value = _invocation.GetEnvironmentVariable(name);
      if (value is not null) {
        settings[name] = value;
      }

      key.Append(value is null ? "-" : $"{value.Length}:{value}").Append(';');
    }

    string id = key.ToString();
    lock (s_transports) {
      if (s_transports.TryGetValue(id, out HttpMessageHandler? shared)) {
        return shared;
      }

      HttpMessageHandler transport = new SharedHandler(new SocketsHttpHandler {
        Proxy = new InvocationProxy(settings),
        UseProxy = true,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
      });
      if (s_transports.Count >= MaxTransports) {
        // Commands still using a forgotten transport keep it until they end.
        s_transports.Clear();
      }

      s_transports[id] = transport;
      return transport;
    }
  }

  /// The GitHub proxy when github_proxy is not configured: the automatic proxy in mainland China
  /// (protocol/config.toml.5.scd, "Region"), otherwise null.
  public string? AutomaticGithubProxy() =>
      LipClient.IsMainlandChina(TimeZone, Locales) ? _automaticGithubProxy : null;

  private sealed class SharedHandler(HttpMessageHandler inner) : DelegatingHandler(inner) {
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) {
      OpenSsl.EnsureLoadable();
      return base.SendAsync(request, cancellationToken);
    }

    // Other commands use it too.
    protected override void Dispose(bool disposing) { }
  }

  private sealed class InvocationProxy(Dictionary<string, string> variables) : IWebProxy {
    public ICredentials? Credentials { get; set; }

    public Uri? GetProxy(Uri destination) =>
        EnvironmentProxy.For(destination, name => variables.GetValueOrDefault(name))
            ?? SystemProxyFor(destination);

    public bool IsBypassed(Uri host) => GetProxy(host) is null;
  }
}
