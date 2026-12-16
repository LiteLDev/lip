namespace Lip.Sdk.Infrastructure;

/// Whether the user is in mainland China (prot/config.toml.5.scd, "Region"), so that lip sends
/// the GitHub requests through the automatic proxy when github_proxy is not configured.
/// LeviLauncher and LeviLauncher for Android decide the same way.
public static class MainlandChina {
  /// The proxy that lip uses when github_proxy is not configured and the user is in mainland
  /// China.
  public const string AutomaticProxy = "https://gh-proxy.org/https://github.com";

  private static readonly string[] _timeZones = [
    "Asia/Shanghai", "Asia/Chongqing", "Asia/Chungking", "Asia/Harbin", "Asia/Urumqi", "PRC",
    "China Standard Time",
  ];

  /// Whether a time zone, by its IANA or Windows id, is one of mainland China.
  public static bool IsTimeZone(string? id) =>
      id is not null && _timeZones.Contains(id, StringComparer.OrdinalIgnoreCase);

  /// Whether a locale, such as zh_CN.UTF-8 or zh-CN, has the region CN, or is zh alone.
  public static bool IsLocale(string? locale) {
    if (string.IsNullOrEmpty(locale)) {
      return false;
    }

    int end = locale.IndexOfAny(['.', '@']);
    string[] subtags = (end < 0 ? locale : locale[..end]).Split('-', '_');
    return subtags is ["zh" or "ZH" or "Zh" or "zH"]
        || subtags.Skip(1).Any(s => s.Equals("CN", StringComparison.OrdinalIgnoreCase));
  }

  /// Whether a time zone or one of the locales says that the user is in mainland China.
  public static bool Detect(string? timeZoneId, IEnumerable<string?> locales) =>
      IsTimeZone(timeZoneId) || locales.Any(IsLocale);

  /// Whether the user of an environment is in mainland China: by its time zone and its locales
  /// (Host.IEnvironment), which the host reads of the system.
  public static bool Of(Host.IEnvironment environment) {
#if DEBUG
    // Tests decide it, so that they behave the same wherever they run. A Release build, which is
    // what lip is released as, has no such hook.
    switch (environment.GetEnvironmentVariable("LIP_TEST_MAINLAND_CHINA")) {
      case "1":
        return true;
      case "0":
        return false;
    }
#endif
    string? timeZone = environment.TimeZone;
    bool result = Detect(timeZone, environment.Locales);
    RunTrace.Write("config", $"time zone {timeZone ?? "(unknown)"}; in mainland China: {result}");
    return result;
  }
}
