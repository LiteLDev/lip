using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using Lip.Sdk.Config;
using Lip.Sdk.Host;

namespace Lip.Cli.Host;

/// What lip tells the SDK about the system for an invocation (IEnvironment): its directories
/// (LipDirectories, protocol/lip-userspace.7.scd, "Directories"); the time zone of the system and, on
/// Windows, the display language and the format locale of the user, elsewhere LC_ALL,
/// LC_MESSAGES and LANG of the invocation (protocol/config.toml.5.scd, "Region"); the proxy of the
/// system; the environment variables of the invocation; and the HTTP transport.
public sealed class LipEnvironment : IEnvironment {
  private readonly Invocation _invocation;
  private readonly HttpMessageHandler _transport;

  public LipEnvironment(Invocation invocation) {
    _invocation = invocation;
    _transport = new OpenSslCheckingHandler(new SocketsHttpHandler {
      Proxy = new InvocationProxy(this),
      UseProxy = true,
    });
  }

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

  public HttpMessageHandler Transport => _transport;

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

  private sealed class OpenSslCheckingHandler(HttpMessageHandler inner) : DelegatingHandler(inner) {
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) {
      OpenSsl.EnsureLoadable();
      return base.SendAsync(request, cancellationToken);
    }
  }

  private sealed class InvocationProxy(LipEnvironment env) : IWebProxy {
    public ICredentials? Credentials { get; set; }

    public Uri? GetProxy(Uri destination) =>
        Config.ProxyFromEnvironment(destination, env) ?? env.ProxyFor(destination);

    public bool IsBypassed(Uri host) => GetProxy(host) is null;
  }
}
