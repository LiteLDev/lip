using System.IO.Abstractions;
using Flurl;
using Flurl.Http;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;

namespace Lip.Sdk.Config;

/// Configuration key constants and operations of the module config (protocol/lip-sdk.3.scd, "config";
/// protocol/config.toml.5.scd).
public static class Config {
  public const string Language = "language";

  public const string RunHooks = "run_hooks";

  public const string Restart = "restart";

  public const string GithubProxy = "github_proxy";

  /// Opens the configuration store for user and workspace scopes; workspace may be null when the
  /// workspace scope is not used.
  public static ConfigStore Open(HostServices host, string? workspace = null) {
    ArgumentNullException.ThrowIfNull(host);
    ArgumentNullException.ThrowIfNull(host.Environment);
    return new ConfigStore(
        SdkTestHooks.FileSystemFor(host.Environment),
        new ReporterUserInteraction(host.Reporter),
        workspace is null ? null : () => workspace,
        host.Environment.ConfigDir,
        () => IsMainlandChina(host.Environment.TimeZone, host.Environment.Locales),
        hasWorkspace: workspace is not null);
  }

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

  /// Describes a github_proxy value for logs (scheme and host only).
  public static string DescribeGithubProxy(string? value, bool configured) =>
      GithubProxyHelper.Describe(configured ? value ?? "" : null);

  /// Returns the effective GitHub proxy URI, or "" for direct access.
  public static string EffectiveGithubProxy(
      string? value,
      bool configured,
      bool inMainlandChina) =>
      configured ? value ?? "" : (inMainlandChina ? GithubProxyHelper.Automatic : "");

  /// Rewrites a GitHub request URL through proxy, or null when no proxy applies.
  public static Uri? Rewrite(string proxy, Uri url) {
    ArgumentNullException.ThrowIfNull(url);
    if (string.IsNullOrEmpty(proxy)) {
      return null;
    }

    return GithubProxyHelper.Rewrite(Url.Parse(proxy), Url.Parse(url.AbsoluteUri)) is { } rewritten
        && Uri.TryCreate(rewritten.ToString(), UriKind.Absolute, out Uri? uri)
        ? uri
        : null;
  }

  /// Checks GitHub reachability through proxy using host's HTTP transport (protocol/lip-tui.1.scd,
  /// "GitHub reachability").
  public static async Task<bool> ProbeAsync(
      string proxy,
      HostServices host,
      CancellationToken cancellationToken = default) {
    ArgumentNullException.ThrowIfNull(host);
    ArgumentNullException.ThrowIfNull(host.Environment);
    GithubProbe probe = new(
        async (url, token) => {
          using IFlurlResponse response = await HostEnvironment.Request(url, host.Environment)
              .AllowAnyHttpStatus()
              .GetAsync(HttpCompletionOption.ResponseHeadersRead, token);
          return response.StatusCode;
        });
    try {
      string? error = await probe.Check(proxy, cancellationToken);
      return error is null;
    }
    catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested) {
      throw new LipException(ErrorCodes.PkgTaskCancelled, "The GitHub probe was cancelled.", ex);
    }
  }

  /// Whether timeZone and locales indicate mainland China (protocol/config.toml.5.scd, "Region").
  public static bool IsMainlandChina(string timeZone, IReadOnlyList<string> locales) =>
      Region.IsMainlandChina(timeZone, locales ?? []);

  /// Resolves the HTTP proxy for url from environment variables via getEnv.GetEnv
  /// (protocol/lip.1.scd, ENVIRONMENT); null when none applies.
  public static Uri? ProxyFromEnvironment(Uri url, IEnvironment getEnv) =>
      HostProxy.FromEnvironment(url, getEnv);
}
