using System.Net.Http;

namespace Lip.Sdk.Host;

/// What the SDK knows of the system through its host (protocol/lip-sdk.3.scd, "Host interfaces").
/// The SDK reads no system directory, environment variable, registry or setting on its own.
public interface IEnvironment {
  string AppName { get; }

  string UserAgent { get; }

  string Platform { get; }

  string ConfigDir { get; }

  string CacheDir { get; }

  string DataDir { get; }

  string StateDir { get; }

  string TimeZone { get; }

  IReadOnlyList<string> Locales { get; }

  Uri? ProxyFor(Uri url);

  string? GetEnv(string name);

  HttpMessageHandler Transport { get; }
}
