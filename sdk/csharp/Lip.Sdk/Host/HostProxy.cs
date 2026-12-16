using System.Collections.Concurrent;
using System.Net;

namespace Lip.Sdk.Host;

/// The proxy of the HTTP requests of the SDK, for the current environment (HostEnvironment): the
/// one that its environment variables http_proxy, https_proxy, all_proxy and no_proxy (or their
/// uppercase names) name, as .NET reads them for a process; without them, the proxy of the system
/// that the environment tells (IEnvironment.ProxyFor). The environment variables are read
/// through IEnvironment.GetEnvironmentVariable, so that a host that carries out the commands of
/// clients with different environment variables in one process, as the daemon of lip does
/// (prot/lip-daemon.1.scd, "Carrying out a command"), sends each through its own proxy.
public sealed class HostProxy : IWebProxy {
  public static readonly HostProxy Instance = new();

  // The user information of the proxies of the system, by host and port (ProxyCredentials).
  private static readonly ConcurrentDictionary<(string Host, int Port), string> s_systemUserInfo =
      new();

  private HostProxy() {
    Credentials = new ProxyCredentials();
  }

  public ICredentials? Credentials { get; set; }

  public Uri? GetProxy(Uri destination) => For(HostEnvironment.Current, destination);

  public bool IsBypassed(Uri host) => GetProxy(host) is null;

  /// The proxy for a URL in an environment, or null when it is reached directly.
  public static Uri? For(IEnvironment environment, Uri destination) {
    Settings settings = Read(environment);
    if (!settings.FromEnvironment) {
      Uri? proxy = environment.ProxyFor(destination);
      if (proxy is not null) {
        (string, int) key = (proxy.Host.ToUpperInvariant(), proxy.Port);
        if (proxy.UserInfo.Length > 0) {
          s_systemUserInfo[key] = proxy.UserInfo;
        } else {
          s_systemUserInfo.TryRemove(key, out _);
        }
      }

      return proxy;
    }

    if (settings.IsBypassed(destination)) {
      return null;
    }

    return destination.Scheme == Uri.UriSchemeHttps
        ? settings.Https ?? settings.All
        : settings.Http ?? settings.All;
  }

  private static Settings Read(IEnvironment environment) {
    string? Variable(string name) =>
        environment.GetEnvironmentVariable(name) is { Length: > 0 } lower
            ? lower
            : environment.GetEnvironmentVariable(name.ToUpperInvariant()) is { Length: > 0 } upper
                ? upper
                : null;

    // As .NET does, HTTP_PROXY is ignored in a CGI program, whose request may set it.
    string? http = environment.GetEnvironmentVariable("http_proxy") is { Length: > 0 } value
        ? value
        : environment.GetEnvironmentVariable("GATEWAY_INTERFACE") is null
            ? environment.GetEnvironmentVariable("HTTP_PROXY")
            : null;
    Uri? httpProxy = Parse(http);
    Uri? httpsProxy = Parse(Variable("https_proxy"));
    Uri? allProxy = Parse(Variable("all_proxy"));
    string[] bypass = (Variable("no_proxy") ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    return new Settings(
        httpProxy is not null || httpsProxy is not null || allProxy is not null,
        httpProxy, httpsProxy, allProxy, bypass);
  }

  /// A proxy URL as .NET reads it from the environment: without a scheme, an HTTP proxy.
  private static Uri? Parse(string? value) {
    if (string.IsNullOrWhiteSpace(value)) {
      return null;
    }

    string url = value.Contains("://", StringComparison.Ordinal) ? value : "http://" + value;
    return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps
            || uri.Scheme.StartsWith("socks", StringComparison.Ordinal))
        ? uri
        : null;
  }

  private sealed record Settings(
      bool FromEnvironment, Uri? Http, Uri? Https, Uri? All, string[] Bypass) {
    public bool IsBypassed(Uri destination) {
      string host = destination.IdnHost;
      foreach (string entry in Bypass) {
        if (entry == "*") {
          return true;
        }

        string domain = entry.TrimStart('*');
        if (domain.StartsWith('.')
            ? host.EndsWith(domain, StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, domain[1..], StringComparison.OrdinalIgnoreCase)
            : string.Equals(host, domain, StringComparison.OrdinalIgnoreCase)
                || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase)) {
          return true;
        }
      }

      return false;
    }
  }

  /// The user name and password in the URL of the proxy, as .NET takes them from it.
  private sealed class ProxyCredentials : ICredentials {
    public NetworkCredential? GetCredential(Uri uri, string authType) {
      Settings settings = Read(HostEnvironment.Current);
      if (!settings.FromEnvironment) {
        // A proxy of the system carries its credentials in its URL (IEnvironment.ProxyFor).
        return s_systemUserInfo.TryGetValue((uri.Host.ToUpperInvariant(), uri.Port), out string? info)
            ? Credential(info)
            : null;
      }

      foreach (Uri? candidate in (Uri?[])[settings.Http, settings.Https, settings.All]) {
        if (candidate is { UserInfo.Length: > 0 }
            && string.Equals(candidate.Host, uri.Host, StringComparison.OrdinalIgnoreCase)
            && candidate.Port == uri.Port) {
          return Credential(candidate.UserInfo);
        }
      }

      return null;
    }

    private static NetworkCredential Credential(string userInfo) {
      string[] parts = userInfo.Split(':', 2);
      return new NetworkCredential(
          Uri.UnescapeDataString(parts[0]),
          parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "");
    }
  }
}
