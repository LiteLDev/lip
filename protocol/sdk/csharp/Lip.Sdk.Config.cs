// The declarations of the lip SDK for C#. What they do is defined by protocol/lip-sdk.3.scd.

using Lip.Sdk.Host;

namespace Lip.Sdk.Config;

/// <summary>Configuration key constants and operations of the module config.</summary>
public static class Config {
  public const string Language = "language";

  public const string RunHooks = "run_hooks";

  public const string Restart = "restart";

  public const string GithubProxy = "github_proxy";

  /// <summary>
  /// Opens the configuration that host.ConfigProvider stores; workspace may be null when the
  /// workspace scope is not used.
  /// </summary>
  public static ConfigStore Open(HostServices host, string? workspace = null) => throw null!;

  /// <summary>
  /// Validates and normalizes a github_proxy value; throws LipException
  /// (ERR_PKG_INVALID_GITHUB_PROXY) when invalid.
  /// </summary>
  public static string NormalizeGithubProxy(string value) => throw null!;

  /// <summary>Whether value is a valid github_proxy value.</summary>
  public static bool IsValidGithubProxy(string value) => throw null!;

  /// <summary>Describes a github_proxy value for logs (scheme and host only).</summary>
  public static string DescribeGithubProxy(string? value, bool configured) => throw null!;

  /// <summary>Returns the effective GitHub proxy URI, or "" for direct access.</summary>
  public static string EffectiveGithubProxy(
      string? value,
      bool configured,
      bool inMainlandChina) => throw null!;

  /// <summary>Rewrites a GitHub request URL through proxy, or null when no proxy applies.</summary>
  public static Uri? Rewrite(string proxy, Uri url) => throw null!;

  /// <summary>Checks GitHub reachability through proxy using host's HTTP transport.</summary>
  public static Task<bool> ProbeAsync(
      string proxy,
      HostServices host,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>Whether timeZone and locales indicate mainland China.</summary>
  public static bool IsMainlandChina(string timeZone, IReadOnlyList<string> locales) =>
      throw null!;

  /// <summary>
  /// Resolves the HTTP proxy for url from environment variables via getEnv.GetEnv; null when none
  /// applies.
  /// </summary>
  public static Uri? ProxyFromEnvironment(Uri url, IEnvironment getEnv) => throw null!;
}

/// <summary>Configuration scope: "user" or "workspace".</summary>
public enum Scope {
  User,
  Workspace,
}

/// <summary>
/// A configuration key and its effective value (null when unset without a default).
/// </summary>
public sealed record Setting(string Key, string? Value);

/// <summary>
/// Reads and changes the configuration of the two scopes, which the host stores.
/// </summary>
public sealed class ConfigStore {
  internal ConfigStore() => throw null!;

  public Task<string?> GetAsync(
      Scope scope,
      string key,
      CancellationToken cancellationToken = default) => throw null!;

  public Task<IReadOnlyList<Setting>> ListAsync(
      Scope scope,
      CancellationToken cancellationToken = default) => throw null!;

  public Task SetAsync(
      Scope scope,
      string key,
      string value,
      CancellationToken cancellationToken = default) => throw null!;

  public Task DeleteAsync(
      Scope scope,
      string key,
      CancellationToken cancellationToken = default) => throw null!;
}
