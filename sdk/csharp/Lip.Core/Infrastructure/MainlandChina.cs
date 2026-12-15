using System.Globalization;

namespace Lip.Core.Infrastructure;

/// Whether the user is in mainland China (protocol/config.toml.md, "Region"), so that lip sends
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

  /// Whether the user of the current invocation is in mainland China: by the time zone of the
  /// system, and, on Windows, the display language and the format locale of the user, elsewhere
  /// LC_ALL, LC_MESSAGES and LANG of the client.
  public static bool OfThisInvocation() {
#if DEBUG
    // Tests decide it, so that they behave the same wherever they run. A Release build, which is
    // what lip is released as, has no such hook.
    switch (Invocation.Current.GetEnvironmentVariable("LIP_TEST_MAINLAND_CHINA")) {
      case "1":
        return true;
      case "0":
        return false;
    }
#endif
    string? timeZone;
    try {
      timeZone = TimeZoneInfo.Local.Id;
    }
    catch (Exception ex) when (ex is InvalidTimeZoneException or TimeZoneNotFoundException) {
      timeZone = null;
    }

    IEnumerable<string?> locales = OperatingSystem.IsWindows()
        ? [CultureInfo.CurrentUICulture.Name, CultureInfo.CurrentCulture.Name]
        : ((string[])["LC_ALL", "LC_MESSAGES", "LANG"])
            .Select(Invocation.Current.GetEnvironmentVariable);
    bool result = Detect(timeZone, locales);
    RunTrace.Write("config", $"time zone {timeZone ?? "(unknown)"}; in mainland China: {result}");
    return result;
  }
}
