using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using Lip.Sdk.Config;
using Lip.Sdk.Host;

namespace Lip.Cli.Host;

/// What lip tells the SDK about the system for an invocation (IEnvironment): its directories
/// (LipDirectories, protocol/lip-userspace.7.scd, "Directories"); the time zone of the system and, on
/// Windows, the display language and the format locale of the user, elsewhere LC_ALL,
/// LC_MESSAGES and LANG of the invocation (protocol/config.toml.5.scd, "Region"); the proxy of the
/// system; the environment variables of the invocation; and the HTTP transport.
public sealed class LipEnvironment(Invocation invocation) : IEnvironment {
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

  public string AppName => "lip";

  public string UserAgent => "lip";

  public string Platform { get; } = HostPlatform();

  public string ConfigDir => LipDirectories.ConfigOf(_invocation);

  public string CacheDir => LipDirectories.CacheOf(_invocation);

  public string DataDir => LipDirectories.DataOf(_invocation);

  public string StateDir => LipDirectories.StateOf(_invocation);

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

  public string? GetEnv(string name) => _invocation.GetEnvironmentVariable(name);

  /// The proxy of the system, as .NET reads it for the process, with its credentials as the user
  /// information of its URL.
  public Uri? ProxyFor(Uri url) {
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
      string? value = GetEnv(name);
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
        Proxy = new InvocationProxy(new Invocation("", settings) {
          OpenStandardInput = () => Stream.Null,
          OpenStandardOutput = () => Stream.Null,
          OpenStandardError = () => Stream.Null,
        }.Environment),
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

  /// Whether this invocation is in mainland China (protocol/config.toml.5.scd, "Region").
  public bool IsMainlandChina() => Config.IsMainlandChina(TimeZone, Locales);

  private static string HostPlatform() {
    string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
    string architecture = RuntimeInformation.OSArchitecture switch {
      Architecture.X64 => "x64",
      Architecture.Arm64 => "arm64",
      Architecture.X86 => "x86",
      Architecture.Arm => "arm",
      Architecture other => other.ToString().ToLowerInvariant(),
    };
    return $"{os}-{architecture}";
  }

  private sealed class SharedHandler(HttpMessageHandler inner) : DelegatingHandler(inner) {
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) {
      OpenSsl.EnsureLoadable();
      return base.SendAsync(request, cancellationToken);
    }

    // Other commands use it too.
    protected override void Dispose(bool disposing) { }
  }

  private sealed class InvocationProxy(LipEnvironment env) : IWebProxy {
    public ICredentials? Credentials { get; set; }

    public Uri? GetProxy(Uri destination) =>
        Config.ProxyFromEnvironment(destination, env) ?? env.ProxyFor(destination);

    public bool IsBypassed(Uri host) => GetProxy(host) is null;
  }
}
