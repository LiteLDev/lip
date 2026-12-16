namespace Lip.Sdk.Host;

/// What the host tells the SDK about where it runs (prot/lip-sdk.3.scd, "Host interfaces",
/// Environment): its name and User-Agent, its platform, its per-user directories, the time zone
/// and locales of the user, the proxy of the system, its environment variables and the HTTP
/// transport. The SDK reads the system only through it: it has no platform code of its own.
/// lip implements it (prot/lip-userspace.7.scd, "Directories"), and so does a launcher.
public interface IEnvironment {
  /// The name of the host, such as "lip".
  string AppName { get; }

  /// The User-Agent of the HTTP requests of the host.
  string UserAgent { get; }

  /// The platform that the host runs on, such as win-x64, linux-x64 or osx-arm64.
  string Platform { get; }

  /// The absolute directory of the configuration of the user (config.toml).
  string ConfigDirectory { get; }

  /// The absolute directory of what can be deleted without losing anything (the cache).
  string CacheDirectory { get; }

  /// The absolute directory of what the host installs to run programs.
  string DataDirectory { get; }

  /// The absolute directory of the state of the host.
  string StateDirectory { get; }

  /// The IANA or Windows id of the time zone of the user, or null when it is not known.
  string? TimeZone { get; }

  /// The locales of the user, such as zh_CN.UTF-8 or zh-CN, most important first; an entry may be
  /// null or empty.
  IReadOnlyList<string?> Locales { get; }

  /// The proxy of the system for a URL, or null when the URL is reached directly. The proxy that
  /// the environment variables http_proxy, https_proxy, all_proxy and no_proxy name comes before
  /// it (HostProxy); a proxy that needs credentials carries them as the user information of its
  /// URL.
  Uri? ProxyFor(Uri destination);

  /// The value of an environment variable of the host, or null when it has none.
  string? GetEnvironmentVariable(string name);

  /// The handler that the HTTP requests of the SDK go through, or null for the handler of .NET
  /// with HostProxy as its proxy. It is read once, when the HTTP requests are configured
  /// (HostEnvironment.ConfigureHttp).
  HttpMessageHandler? HttpHandler { get; }
}
