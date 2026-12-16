// The public API of the C# SDK of lip (package Lip.Sdk, assembly Lip.Sdk): namespace
// Lip.Sdk.Config.
//
// The files of prot/sdk/csharp/ are the normative API of the C# SDK: the public types and
// members that carry out what the clients of the SDK need (the lip command-line program, and the
// capabilities that the launchers LeviLauncher and LeviLauncher-Android need of all SDKs of lip),
// with every public type that their signatures reach. A public type or member of Lip.Sdk that
// these files do not declare is not part of the API (prot/lip-protocol.7.scd). What the SDK does
// is defined by the other pages of prot/; the doc comments name them.
//
// Convention: declarations only. Every member with a body has the body `=> throw null!;`;
// initializers of fields and properties are left out, and so is `async` (a method that returns
// Task or ValueTask is asynchronous). Of the attributes, only those that change how the API is
// called (nullability, [Flags], [Obsolete]) are kept. A type lists its public properties and
// fields, but of its methods and constructors only those that are part of the API; a class
// none of whose constructors is part of the API lists an internal one, so that it gets no
// default one.

using Lip.Sdk.Infrastructure;
using System.IO.Abstractions;

namespace Lip.Sdk.Config;

/// <summary>
/// The scope of a configuration key (prot/config.toml.5.scd).
/// </summary>
public enum Scope {
  /// <summary>
  /// The user configuration: config.toml in the config directory.
  /// </summary>
  User,
  /// <summary>
  /// The workspace configuration: .lip/config.toml in a workspace.
  /// </summary>
  Workspace
}

/// <summary>
/// A configuration key with its value: what the file gives it, else its default; null for a key
/// without a default that the file gives no value.
/// </summary>
public sealed record Setting(string Key, string? Value);

/// <summary>
/// Reads and writes the configuration of the two scopes (prot/config.toml.5.scd): the user
/// configuration, &lt;Config&gt;/config.toml (config.schema.toml), whose keys are github_proxy and
/// language, both without a default, and run_hooks, a boolean, default true; and the workspace
/// configuration, .lip/config.toml in the workspace root (workspace-config.schema.toml), whose
/// only key is restart, default "never". A missing, unreadable or invalid file means every key of
/// its scope is absent: it takes its default, or has no value; one that is unreadable or invalid
/// is reported to the user. When config.toml is missing, the user configuration is read from a
/// liprc.json of lip v0.x, which is then converted to config.toml (prot/lip-compatibility.7.scd,
/// "liprc.json").
///
/// workspaceRoot gives the workspace root of Scope.Workspace, the current directory without it;
/// configDirectory is the config directory, that of the host environment
/// (Host.HostEnvironment.Current) without it; inMainlandChina decides whether the user is in
/// mainland China (Region), MainlandChina.Of(Host.HostEnvironment.Current) without it, for
/// EffectiveGithubProxyAsync.
///
/// The changes (SetAsync, DeleteAsync) of the files by this process are made one at a time: each
/// reads the file and writes it whole, atomically.
/// </summary>
public class ConfigStore(
    IFileSystem fileSystem,
    IUserInteraction userInteraction,
    Func<string>? workspaceRoot = null,
    string? configDirectory = null,
    Func<bool>? inMainlandChina = null) {
  /// <summary>
  /// The name of the configuration file of each scope.
  /// </summary>
  public const string FileName = "config.toml";

  /// <summary>
  /// The configuration file of lip v0.x in the config directory (prot/lip-compatibility.7.scd,
  /// "liprc.json").
  /// </summary>
  public const string LiprcFileName = "liprc.json";

  public const string GithubProxyKey = "github_proxy";

  public const string LanguageKey = "language";

  public const string RunHooksKey = "run_hooks";

  /// <summary>
  /// The values of language (prot/config.toml.5.scd, "User configuration").
  /// </summary>
  public static readonly IReadOnlyList<string> Languages;

  public const string RestartKey = "restart";

  public const string RestartNever = "never";

  public const string RestartOnFailure = "on-failure";

  /// <summary>
  /// Whether the store reads a liprc.json without converting it: it writes no config.toml and
  /// keeps liprc.json (prot/lip.1.scd, "Dry run"). SetAsync and DeleteAsync of such a store
  /// throw InvalidOperationException.
  /// </summary>
  public bool DryRun { get; init; }

  /// <summary>
  /// The value of a key of the scope: what the file gives it, else its default; null when it has
  /// no value. A name that is not a key of the scope throws ArgumentException.
  /// </summary>
  public Task<string?> GetAsync(
      Scope scope,
      string name,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Every key of the scope with its value, in the order of its keys.
  /// </summary>
  public Task<IReadOnlyList<Setting>> ListAsync(
      Scope scope,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Sets a key of the scope, which may be "", rewriting its file atomically, with format and
  /// without the keys at their default. An invalid key or value throws ArgumentException and
  /// changes nothing: a file with it would be invalid against the schema of the scope.
  /// </summary>
  public Task SetAsync(
      Scope scope,
      string name,
      string value,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// Removes a key from the file of the scope, so that it takes its default or has no value,
  /// rewriting the file atomically. A name that is not a key of the scope throws
  /// ArgumentException.
  /// </summary>
  public Task DeleteAsync(
      Scope scope,
      string name,
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The value of github_proxy: a URI, "" (GitHub is reached directly), or null when it is not
  /// configured.
  /// </summary>
  public Task<string?> GithubProxyAsync(CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The proxy that the GitHub requests go through (GithubProxy.Effective of github_proxy): ""
  /// for none.
  /// </summary>
  public Task<string> EffectiveGithubProxyAsync(
      CancellationToken cancellationToken = default) => throw null!;

  /// <summary>
  /// The value of run_hooks, true by default.
  /// </summary>
  public Task<bool> RunHooksAsync(CancellationToken cancellationToken = default) => throw null!;
}

/// <summary>
/// Thrown by GithubProxy.Normalize for a value that is not an http or https URL with a host.
/// Its message is the stable error code ERR_PKG_INVALID_GITHUB_PROXY (GithubProxy.ErrInvalid).
/// </summary>
public sealed class InvalidGithubProxyException : FormatException {
  // No public constructor.
  internal InvalidGithubProxyException() => throw null!;

  /// <summary>
  /// The stable error code, GithubProxy.ErrInvalid.
  /// </summary>
  public string Code => throw null!;

  /// <summary>
  /// The value that was not accepted.
  /// </summary>
  public string Value { get; }
}

/// <summary>
/// The github_proxy configuration key (prot/config.toml.5.scd, "User configuration"): a URI that
/// a GitHub request is sent through, as the URI followed by the whole URL of the request; an
/// empty or absent one is no proxy.
/// </summary>
public static partial class GithubProxy {
  /// <summary>
  /// The automatic proxy: the proxy of the GitHub requests when github_proxy is not configured
  /// and the user is in mainland China (Region).
  /// </summary>
  public const string Automatic = "https://gh-proxy.org/https://github.com";

  /// <summary>
  /// Automatic, under the name the launchers give it: the proxy their settings show and restore
  /// when none was saved.
  /// </summary>
  public const string Default = Automatic;

  /// <summary>
  /// The error code of Normalize for a value that is not an http or https URL with a host.
  /// </summary>
  public const string ErrInvalid = "ERR_PKG_INVALID_GITHUB_PROXY";

  /// <summary>
  /// The proxy that the GitHub requests go through (prot/config.toml.5.scd, "User
  /// configuration"): when github_proxy is configured (value is not null), its value, where ""
  /// sends them directly; when it is not, Automatic when the user is in mainland China, and ""
  /// (directly) otherwise. inMainlandChina is called only when github_proxy is not configured.
  /// </summary>
  public static string Effective(string? value, Func<bool> inMainlandChina) => throw null!;

  /// <summary>
  /// Validates and normalises a GitHub proxy that a user typed into a settings page, as the
  /// launchers do: white space around it is trimmed; an empty value selects Default; otherwise it
  /// must be an absolute http or https URL with a host, written with "://" and valid as
  /// github_proxy (IsValid), and its path loses its trailing '/'s. Anything else throws
  /// InvalidGithubProxyException. It is a launcher's input rule, stricter than github_proxy: a
  /// program that writes config.toml validates with IsValid instead.
  /// </summary>
  public static string Normalize(string raw) => throw null!;

  /// <summary>
  /// Whether a string is a valid value of github_proxy (config.schema.toml): empty, or a URI. A
  /// Windows or Unix path is not one.
  /// </summary>
  public static bool IsValid(string value) => throw null!;

  /// <summary>
  /// A github_proxy value for a log: only its scheme and host, since its user info, path or
  /// query may carry a token. Null is a github_proxy that is not configured.
  /// </summary>
  public static string Describe(string? value) => throw null!;

  /// <summary>
  /// The URL of a GitHub request to url sent through proxy; null when no proxy applies: the
  /// proxy is null or empty, the request is not a GitHub request (an HTTPS request whose host is
  /// github.com, or ends with .github.com or .githubusercontent.com), or the result is the
  /// request's own URL.
  /// </summary>
  public static string? Rewrite(string? proxy, string url) => throw null!;
}

/// <summary>
/// The region rule of prot/config.toml.5.scd, "Region": whether the user is in mainland China,
/// so that the GitHub requests go through the automatic proxy when github_proxy is not
/// configured (GithubProxy.Effective). It reads nothing of the system: the host passes the time
/// zone and the locales.
/// </summary>
public static class Region {
  /// <summary>
  /// Whether the user is in mainland China: the time zone is one of mainland China
  /// (IsMainlandChinaTimeZone), or one of the locales says so (LocaleSaysMainlandChina). Either
  /// is enough. The arguments are compared as they are.
  /// </summary>
  public static bool IsMainlandChina(string? timeZone, IEnumerable<string?> locales) => throw null!;

  /// <summary>
  /// Whether a time zone, by its IANA or Windows id, is one of mainland China: Asia/Shanghai,
  /// Asia/Chongqing, Asia/Chungking, Asia/Harbin, Asia/Urumqi, PRC or China Standard Time,
  /// compared ASCII case-insensitively.
  /// </summary>
  public static bool IsMainlandChinaTimeZone(string? timeZone) => throw null!;

  /// <summary>
  /// Whether a locale says that the user is in mainland China: without what follows its first
  /// '.' or '@', one of its subtags (its parts between '-' and '_') after the first is CN, or it
  /// is the single subtag zh; compared ASCII case-insensitively.
  /// </summary>
  public static bool LocaleSaysMainlandChina(string? locale) => throw null!;
}
