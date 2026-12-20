using System.Text.RegularExpressions;
using Flurl;

namespace Lip.Sdk.Config;

/// Thrown by GithubProxy.Normalize for a value that is not an http or https URL with a host.
/// Its message is the stable error code ERR_PKG_INVALID_GITHUB_PROXY (GithubProxy.ErrInvalid).
internal sealed class InvalidGithubProxyException : FormatException {
  internal InvalidGithubProxyException(string value) : base(GithubProxyHelper.ErrInvalid) => Value = value;

  /// The stable error code, GithubProxyHelper.ErrInvalid.
  public string Code => GithubProxyHelper.ErrInvalid;

  /// The value that was not accepted.
  public string Value { get; }
}

/// The `github_proxy` configuration key (protocol/config.toml.5.scd, "User configuration"): a URI
/// that a GitHub request is sent through, as the URI followed by the whole URL of the request; an
/// empty or absent one is no proxy.
internal static partial class GithubProxyHelper {
  /// The automatic proxy: the proxy of the GitHub requests when github_proxy is not configured
  /// and the user is in mainland China (Region).
  public const string Automatic = "https://gh-proxy.org/https://github.com";

  /// Automatic, under the name the launchers give it: the proxy their settings show and restore
  /// when none was saved.
  public const string Default = Automatic;

  /// The error code of Normalize for a value that is not an http or https URL with a host.
  public const string ErrInvalid = "ERR_PKG_INVALID_GITHUB_PROXY";

  /// Endings of a github_proxy value that it is read without, so that a value written for the
  /// URL of a request without its host still works.
  private static readonly string[] _endings = ["/https://github.com", "/github.com"];

  /// The syntax of a URI (RFC 3986) as the format "uri" of config.schema.toml checks it: a
  /// scheme, then ':' and the rest, of the characters that a URI may hold.
  [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*:[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=%]*$")]
  private static partial Regex UriSyntax();

  /// The proxy that the GitHub requests go through (protocol/config.toml.5.scd, "User
  /// configuration"): when github_proxy is configured (value is not null), its value, where ""
  /// sends them directly; when it is not, Automatic when the user is in mainland China, and ""
  /// (directly) otherwise. inMainlandChina is called only when github_proxy is not configured.
  public static string Effective(string? value, Func<bool> inMainlandChina) =>
      value ?? (inMainlandChina() ? Automatic : "");

  /// Validates and normalises a GitHub proxy that a user typed into a settings page, as the
  /// launchers do: white space around it is trimmed; an empty value selects Default (the
  /// settings' "restore the default"); otherwise it must be an absolute http or https URL with a
  /// host, written with "://" and valid as github_proxy (IsValid), and its path loses its
  /// trailing '/'s. Anything else throws InvalidGithubProxyException.
  ///
  /// It is a launcher's input rule, stricter than github_proxy: it accepts no empty value, which
  /// in config.toml sends the GitHub requests directly. A program that writes config.toml
  /// validates with IsValid instead.
  public static string Normalize(string raw) {
    string trimmed = raw.Trim();
    if (trimmed.Length == 0) {
      return Default;
    }

    if (!IsValid(trimmed) || !trimmed.Contains("://", StringComparison.Ordinal)
        || !Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) || uri.IsFile || uri.IsUnc
        || uri.Host.Length == 0
        || !(uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
            || uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))) {
      throw new InvalidGithubProxyException(raw);
    }

    // The text after the authority is kept as written, its path without the trailing '/'s.
    int authorityEnd = trimmed.IndexOf("://", StringComparison.Ordinal) + 3;
    int pathStart = trimmed.IndexOfAny(['/', '?', '#'], authorityEnd);
    if (pathStart < 0) {
      return trimmed;
    }

    int pathEnd = trimmed.IndexOfAny(['?', '#'], pathStart);
    string path = pathEnd < 0 ? trimmed[pathStart..] : trimmed[pathStart..pathEnd];
    string rest = pathEnd < 0 ? "" : trimmed[pathEnd..];
    return trimmed[..pathStart] + path.TrimEnd('/') + rest;
  }

  /// Whether a string is a valid value of github_proxy (config.schema.toml): empty, or a URI. A
  /// Windows or Unix path is not one.
  public static bool IsValid(string value) =>
      value.Length == 0
      || (UriSyntax().IsMatch(value) && Uri.TryCreate(value, UriKind.Absolute, out _));

  /// A github_proxy value for a log: only its scheme and host, since its user info, path or
  /// query may carry a token. Null is a github_proxy that is not configured.
  public static string Describe(string? value) =>
      value switch {
        null => "(not configured)",
        "" => "(empty: GitHub is reached directly)",
        _ when Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) && uri.Host != "" =>
            $"{uri.Scheme}://{uri.Host}/...",
        _ => "(a value that is not an absolute URL)",
      };

  /// The URL of a GitHub request to url sent through proxy; null when no proxy applies: the
  /// proxy is null or empty, the request is not a GitHub request (an HTTPS request whose host is
  /// github.com, or ends with .github.com or .githubusercontent.com), or the result is the
  /// request's own URL.
  public static string? Rewrite(string? proxy, string url) =>
      string.IsNullOrEmpty(proxy) ? null : Rewrite(Url.Parse(proxy), Url.Parse(url))?.ToString();

  /// Whether a request to url is a GitHub request: an HTTPS request whose host is github.com,
  /// or ends with .github.com or .githubusercontent.com.
  internal static bool IsGithub(Url url) {
    if (!string.Equals(url.Scheme, "https", StringComparison.OrdinalIgnoreCase)) {
      return false;
    }

    string host = url.Host.ToLowerInvariant();
    return host == "github.com"
        || host.EndsWith(".github.com", StringComparison.Ordinal)
        || host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
  }

  /// What the URL of a request is appended to: the value of the proxy, without an ending of
  /// _endings, followed by "/".
  internal static string Prefix(Url proxy) {
    string value = proxy.ToString();
    if (value.EndsWith('/')) {
      value = value[..^1];
    }

    foreach (string ending in _endings) {
      if (value.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) {
        value = value[..^ending.Length];
        break;
      }
    }

    return value + "/";
  }

  /// The URL of a GitHub request sent through the proxy, or null if no proxy applies.
  internal static Url? Rewrite(Url? proxy, Url url) {
    if (proxy is null || proxy.ToString().Length == 0 || !IsGithub(url)) {
      return null;
    }

    string original = url.ToString();
    string proxied = Prefix(proxy) + original;
    return proxied == original ? null : Url.Parse(proxied);
  }
}
