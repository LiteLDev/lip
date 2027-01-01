// The declarations of the lip SDK for C#. What they do is defined by protocol/lip-sdk.3.scd.

namespace Lip.Sdk.Config;

/// <summary>Operations of the module config.</summary>
public static class Config {
  /// <summary>
  /// Validates and normalizes a github_proxy value; throws LipException
  /// (ERR_PKG_INVALID_GITHUB_PROXY) when invalid.
  /// </summary>
  public static string NormalizeGithubProxy(string value) => throw null!;

  /// <summary>Whether value is a valid github_proxy value.</summary>
  public static bool IsValidGithubProxy(string value) => throw null!;

  /// <summary>Rewrites a GitHub request URL through proxy, or null when no proxy applies.</summary>
  public static Uri? Rewrite(string proxy, Uri url) => throw null!;

  /// <summary>Whether timeZone and locales indicate mainland China.</summary>
  public static bool IsMainlandChina(string timeZone, IReadOnlyList<string> locales) =>
      throw null!;
}
