using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Config;

/// The region rule of protocol/config.toml.5.scd, "Region": whether the user is in mainland China,
/// so that the GitHub requests go through the automatic proxy when github_proxy is not
/// configured (Config.EffectiveGithubProxy). lip, LeviLauncher and LeviLauncher for Android decide the
/// same way. It reads nothing of the system: the host passes the time zone and the locales.
internal static class Region {
  private static readonly string[] _timeZones = [
    "Asia/Shanghai", "Asia/Chongqing", "Asia/Chungking", "Asia/Harbin", "Asia/Urumqi", "PRC",
    "China Standard Time",
  ];

  /// Whether the user is in mainland China: the time zone is one of mainland China
  /// (IsMainlandChinaTimeZone), or one of the locales says so (LocaleSaysMainlandChina). Either
  /// is enough. The arguments are compared as they are: a caller that reads them from a file or
  /// the registry trims them first.
  public static bool IsMainlandChina(string? timeZone, IEnumerable<string?> locales) =>
      IsMainlandChinaTimeZone(timeZone) || locales.Any(LocaleSaysMainlandChina);

  /// Whether a time zone, by its IANA or Windows id, is one of mainland China: Asia/Shanghai,
  /// Asia/Chongqing, Asia/Chungking, Asia/Harbin, Asia/Urumqi, PRC or China Standard Time,
  /// compared ASCII case-insensitively.
  public static bool IsMainlandChinaTimeZone(string? timeZone) =>
      timeZone is not null && _timeZones.Contains(timeZone, AsciiIgnoreCaseComparer.Instance);

  /// Whether a locale says that the user is in mainland China: without what follows its first
  /// '.' or '@', one of its subtags (its parts between '-' and '_') after the first is CN, or it
  /// is the single subtag zh; compared ASCII case-insensitively. So "zh_CN.UTF-8", "en_CN",
  /// "zh-Hans-CN" and "zh" say so, and "zh-Hans", "zh_TW" and "en_US" do not.
  public static bool LocaleSaysMainlandChina(string? locale) {
    if (string.IsNullOrEmpty(locale)) {
      return false;
    }

    int end = locale.IndexOfAny(['.', '@']);
    string[] subtags = (end < 0 ? locale : locale[..end]).Split('-', '_');
    AsciiIgnoreCaseComparer ascii = AsciiIgnoreCaseComparer.Instance;
    return (subtags.Length == 1 && ascii.Equals(subtags[0], "zh"))
        || subtags.Skip(1).Any(s => ascii.Equals(s, "CN"));
  }
}
