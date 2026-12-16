using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using Lip.Sdk.Host;

namespace Lip.Cli.Host;

/// What lip tells the SDK about the system for an invocation (IEnvironment): its directories
/// (LipDirectories, prot/lip-userspace.7.scd, "Directories"); the time zone of the system and, on
/// Windows, the display language and the format locale of the user, elsewhere LC_ALL,
/// LC_MESSAGES and LANG of the invocation (prot/config.toml.5.scd, "Region"); the proxy of the
/// system, which .NET reads; and the environment variables of the invocation.
public sealed class LipEnvironment(Invocation invocation) : IEnvironment {
  public string AppName => "lip";

  public string UserAgent => "lip";

  public string Platform { get; } = HostPlatform();

  public string ConfigDirectory => LipDirectories.ConfigOf(invocation);

  public string CacheDirectory => LipDirectories.CacheOf(invocation);

  public string DataDirectory => LipDirectories.DataOf(invocation);

  public string StateDirectory => LipDirectories.StateOf(invocation);

  public string? TimeZone {
    get {
      try {
        return TimeZoneInfo.Local.Id;
      }
      catch (Exception ex) when (ex is InvalidTimeZoneException or TimeZoneNotFoundException) {
        return null;
      }
    }
  }

  public IReadOnlyList<string?> Locales => OperatingSystem.IsWindows()
      ? [CultureInfo.CurrentUICulture.Name, CultureInfo.CurrentCulture.Name]
      : [.. ((string[])["LC_ALL", "LC_MESSAGES", "LANG"])
          .Select(invocation.GetEnvironmentVariable)];

  public HttpMessageHandler? HttpHandler => null;

  public string? GetEnvironmentVariable(string name) => invocation.GetEnvironmentVariable(name);

  /// The proxy of the system, as .NET reads it for the process, with its credentials as the user
  /// information of its URL.
  public Uri? ProxyFor(Uri destination) {
    IWebProxy system = HttpClient.DefaultProxy;
    if (system.IsBypassed(destination) || system.GetProxy(destination) is not Uri proxy
        || proxy == destination) {
      return null;
    }

    if (proxy.UserInfo.Length == 0
        && system.Credentials?.GetCredential(proxy, "Basic") is NetworkCredential credential
        && credential.UserName.Length > 0) {
      proxy = new UriBuilder(proxy) {
        UserName = Uri.EscapeDataString(credential.UserName),
        Password = Uri.EscapeDataString(credential.Password),
      }.Uri;
    }

    return proxy;
  }

  /// The platform lip runs on, as the platforms of prot/lip-workspace.7.scd name them.
  private static string HostPlatform() {
    string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
    string architecture = RuntimeInformation.OSArchitecture switch {
      Architecture.X64 => "x64",
      Architecture.Arm64 => "arm64",
      Architecture.X86 => "x86",
      Architecture.Arm => "arm",
      Architecture other => other.ToString().ToLowerInvariant(),
    };
    return $"{os}-{architecture}";
  }
}
