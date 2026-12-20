using System.Net;

namespace Lip.Sdk.Host;

/// Internal proxy resolution from environment variables (protocol/lip.1.scd, ENVIRONMENT).
internal static class HostProxy {
  /// Resolves the HTTP proxy for url from environment variables via getEnv.GetEnv
  /// (protocol/lip.1.scd, ENVIRONMENT); null when none applies.
  public static Uri? FromEnvironment(Uri url, IEnvironment getEnv) {
    ArgumentNullException.ThrowIfNull(url);
    ArgumentNullException.ThrowIfNull(getEnv);
    Settings settings = Read(getEnv);
    if (!settings.FromEnvironment || settings.IsBypassed(url)) {
      return null;
    }

    return url.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
        ? settings.Https ?? settings.All
        : settings.Http ?? settings.All;
  }

  private static Settings Read(IEnvironment environment) {
    string? Variable(string name) =>
        environment.GetEnv(name) is { Length: > 0 } lower
            ? lower
            : environment.GetEnv(name.ToUpperInvariant()) is { Length: > 0 } upper
                ? upper
                : null;

    // As .NET does, HTTP_PROXY is ignored in a CGI program, whose request may set it.
    string? http = environment.GetEnv("http_proxy") is { Length: > 0 } value
        ? value
        : environment.GetEnv("GATEWAY_INTERFACE") is null
            ? environment.GetEnv("HTTP_PROXY")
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
}
