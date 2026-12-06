using System.Globalization;
using Lip.Cli.Tui.I18n;

namespace Lip.Cli.Tui.Widgets;

/// What the rows of lists and of details are written with.
public static class Cells {
  /// The text in exactly width columns: cut with an ellipsis when it is longer, followed by
  /// spaces when it is shorter.
  public static string Pad(string text, int width) {
    string fit = TextWidth.Fit(text, Math.Max(0, width));
    return fit + new string(' ', Math.Max(0, width - TextWidth.Of(fit)));
  }

  /// The text at the right of exactly width columns: cut with an ellipsis when it is longer,
  /// after spaces when it is shorter.
  public static string PadLeft(string text, int width) {
    string fit = TextWidth.Fit(text, Math.Max(0, width));
    return new string(' ', Math.Max(0, width - TextWidth.Of(fit))) + fit;
  }

  /// A day as 2026-11-01; nothing for no day.
  public static string Date(DateTimeOffset? time) =>
      time?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

  /// The last part of the id of a package, without a variant.
  public static string BareName(string id) {
    string bare = id.Split('#')[0];
    return bare[(bare.LastIndexOf('/') + 1)..];
  }

  /// A count in short, as Intl.NumberFormat of JavaScript writes it in the language of the
  /// interface with notation "compact" and at most one decimal: 999, 1.2K, 55.9K, 1M in English;
  /// 9999, 1.2万, 100万, 1.2亿 in Simplified Chinese; 1.2萬, 1.2億 in Traditional Chinese. The
  /// decimal is rounded half away from zero, and dropped when it is 0.
  public static string Compact(long count) {
    (decimal Size, string Unit)[] units = L.Current switch {
      Language.ZhHans => [(1e4m, "万"), (1e8m, "亿"), (1e12m, "万亿")],
      Language.ZhHant => [(1e4m, "萬"), (1e8m, "億"), (1e12m, "兆")],
      _ => [(1e3m, "K"), (1e6m, "M"), (1e9m, "B"), (1e12m, "T")],
    };
    if (count < units[0].Size) {
      return count.ToString(CultureInfo.InvariantCulture);
    }

    int unit = 0;
    while (unit + 1 < units.Length && count >= units[unit + 1].Size) {
      unit++;
    }

    decimal scaled = Math.Round(count / units[unit].Size, 1, MidpointRounding.AwayFromZero);
    // 999,950 is 1M, not 1000K.
    if (unit + 1 < units.Length && scaled * units[unit].Size >= units[unit + 1].Size) {
      unit++;
      scaled = Math.Round(count / units[unit].Size, 1, MidpointRounding.AwayFromZero);
    }

    return scaled.ToString("0.#", CultureInfo.InvariantCulture) + units[unit].Unit;
  }

  /// A count in full, with its thousands apart: 55,912.
  public static string Count(long count) => count.ToString("N0", CultureInfo.InvariantCulture);

  /// A day (in UTC) as the language of the interface writes it: Mar 5, 2026; 2026年3月5日.
  /// Nothing for no day.
  public static string Day(DateTimeOffset? time) {
    if (time is not { } t) {
      return "";
    }

    DateTimeOffset day = t.ToUniversalTime();
    return L.Current == Language.En
        ? day.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)
        : $"{day.Year}年{day.Month}月{day.Day}日";
  }

  /// How long before now a time was, as Intl.RelativeTimeFormat of JavaScript writes it in
  /// the language of the interface with numeric "auto": the largest of years of 365 days,
  /// months of 30 days, weeks, days, hours and minutes that it is at least one of, cut down to a
  /// whole number of it; now under a minute, and for a time after now. Nothing for no time.
  public static string Ago(DateTimeOffset? time, DateTimeOffset now) {
    if (time is not { } t) {
      return "";
    }

    long seconds = (long)Math.Round((now - t).TotalSeconds, MidpointRounding.AwayFromZero);
    foreach ((long size, Func<long, string> text) in (
        (long, Func<long, string>)[]) [
          (365 * 86400, Years), (30 * 86400, Months), (7 * 86400, Weeks), (86400, Days),
          (3600, Hours), (60, Minutes),
        ]) {
      if (seconds >= size) {
        return text(seconds / size);
      }
    }

    return L.T("now", "现在", "現在");
  }

  private static string Years(long n) => n == 1
      ? L.T("last year", "去年", "去年")
      : L.T($"{n} years ago", $"{n}年前", $"{n} 年前");

  private static string Months(long n) => n == 1
      ? L.T("last month", "上个月", "上個月")
      : L.T($"{n} months ago", $"{n}个月前", $"{n} 個月前");

  private static string Weeks(long n) => n == 1
      ? L.T("last week", "上周", "上週")
      : L.T($"{n} weeks ago", $"{n}周前", $"{n} 週前");

  private static string Days(long n) => n switch {
    1 => L.T("yesterday", "昨天", "昨天"),
    2 => L.T("2 days ago", "前天", "前天"),
    _ => L.T($"{n} days ago", $"{n}天前", $"{n} 天前"),
  };

  private static string Hours(long n) => n == 1
      ? L.T("1 hour ago", "1小时前", "1 小時前")
      : L.T($"{n} hours ago", $"{n}小时前", $"{n} 小時前");

  private static string Minutes(long n) => n == 1
      ? L.T("1 minute ago", "1分钟前", "1 分鐘前")
      : L.T($"{n} minutes ago", $"{n}分钟前", $"{n} 分鐘前");
}
