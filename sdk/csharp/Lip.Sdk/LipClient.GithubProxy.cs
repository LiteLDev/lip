using Flurl;
using Lip.Sdk.Internal.Config;

namespace Lip.Sdk;

/// Rules for the settings of a host (protocol/config.toml.5.scd).
public sealed partial class LipClient {
  /// Validates and normalizes a github_proxy value; throws LipException
  /// (ERR_PKG_INVALID_GITHUB_PROXY) when invalid.
  public static string NormalizeGithubProxy(string value) {
    ArgumentNullException.ThrowIfNull(value);
    try {
      return GithubProxyHelper.Normalize(value);
    }
    catch (InvalidGithubProxyException ex) {
      throw new LipException(
          ErrorCodes.PkgInvalidGithubProxy,
          $"'{value}' is not a valid GitHub proxy URL.",
          ex);
    }
  }

  /// Whether value is a valid github_proxy value (protocol/config.toml.5.scd, github_proxy).
  public static bool IsValidGithubProxy(string value) =>
      value is not null && GithubProxyHelper.IsValid(value);

  /// Rewrites a GitHub request URL through proxy, or null when no proxy applies.
  public static Uri? RewriteGithubUrl(string proxy, Uri url) {
    ArgumentNullException.ThrowIfNull(url);
    if (string.IsNullOrEmpty(proxy)) {
      return null;
    }

    return GithubProxyHelper.Rewrite(Url.Parse(proxy), Url.Parse(url.AbsoluteUri)) is { } rewritten
        && Uri.TryCreate(rewritten.ToString(), UriKind.Absolute, out Uri? uri)
        ? uri
        : null;
  }

  /// Whether timeZone and locales indicate mainland China (protocol/config.toml.5.scd, "Region").
  public static bool IsMainlandChina(string timeZone, IReadOnlyList<string> locales) =>
      Region.IsMainlandChina(timeZone, locales ?? []);
}
