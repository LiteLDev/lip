using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;

namespace Lip.Cli.Tests.Tui;

/// How counts and dates are written, as Intl.NumberFormat and Intl.RelativeTimeFormat of
/// JavaScript write them on levimc.org (en, zh-CN, zh-Hant).
public sealed class CellsTests {
  [Theory]
  [InlineData(0, "0", "0", "0")]
  [InlineData(999, "999", "999", "999")]
  [InlineData(1000, "1K", "1000", "1000")]
  [InlineData(1049, "1K", "1049", "1049")]
  [InlineData(1050, "1.1K", "1050", "1050")]
  [InlineData(9999, "10K", "9999", "9999")]
  [InlineData(10000, "10K", "1万", "1萬")]
  [InlineData(12345, "12.3K", "1.2万", "1.2萬")]
  [InlineData(99950, "100K", "10万", "10萬")]
  [InlineData(123456, "123.5K", "12.3万", "12.3萬")]
  [InlineData(999949, "999.9K", "100万", "100萬")]
  [InlineData(999950, "1M", "100万", "100萬")]
  [InlineData(12345678, "12.3M", "1234.6万", "1234.6萬")]
  [InlineData(99999999, "100M", "1亿", "1億")]
  [InlineData(123456789, "123.5M", "1.2亿", "1.2億")]
  [InlineData(10000000000, "10B", "100亿", "100億")]
  public void Compact_IsThatOfIntlNumberFormat(long count, string en, string zhHans, string zhHant) {
    Assert.Equal(en, L.In(Language.En, () => Cells.Compact(count)));
    Assert.Equal(zhHans, L.In(Language.ZhHans, () => Cells.Compact(count)));
    Assert.Equal(zhHant, L.In(Language.ZhHant, () => Cells.Compact(count)));
  }

  private static readonly DateTimeOffset _now = new(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);

  [Theory]
  [InlineData(0, "now", "现在", "現在")]
  [InlineData(59, "now", "现在", "現在")]
  [InlineData(60, "1 minute ago", "1分钟前", "1 分鐘前")]
  [InlineData(5 * 60, "5 minutes ago", "5分钟前", "5 分鐘前")]
  [InlineData(3600, "1 hour ago", "1小时前", "1 小時前")]
  [InlineData(23 * 3600, "23 hours ago", "23小时前", "23 小時前")]
  [InlineData(86400, "yesterday", "昨天", "昨天")]
  [InlineData(2 * 86400, "2 days ago", "前天", "前天")]
  [InlineData(3 * 86400, "3 days ago", "3天前", "3 天前")]
  [InlineData(7 * 86400, "last week", "上周", "上週")]
  [InlineData(29 * 86400, "4 weeks ago", "4周前", "4 週前")]
  [InlineData(30 * 86400, "last month", "上个月", "上個月")]
  [InlineData(364 * 86400, "12 months ago", "12个月前", "12 個月前")]
  [InlineData(365 * 86400, "last year", "去年", "去年")]
  [InlineData(4 * 365 * 86400, "4 years ago", "4年前", "4 年前")]
  // A time after now is now.
  [InlineData(-86400, "now", "现在", "現在")]
  public void Ago_IsThatOfIntlRelativeTimeFormat(
      long seconds, string en, string zhHans, string zhHant) {
    DateTimeOffset time = _now.AddSeconds(-seconds);

    Assert.Equal(en, L.In(Language.En, () => Cells.Ago(time, _now)));
    Assert.Equal(zhHans, L.In(Language.ZhHans, () => Cells.Ago(time, _now)));
    Assert.Equal(zhHant, L.In(Language.ZhHant, () => Cells.Ago(time, _now)));
    Assert.Equal("", Cells.Ago(null, _now));
  }

  [Fact]
  public void Day_IsALocalizedDate() {
    DateTimeOffset day = new(2026, 3, 5, 23, 0, 0, TimeSpan.FromHours(-2));

    // The day in UTC.
    Assert.Equal("Mar 6, 2026", L.In(Language.En, () => Cells.Day(day)));
    Assert.Equal("2026年3月6日", L.In(Language.ZhHans, () => Cells.Day(day)));
    Assert.Equal("2026年3月6日", L.In(Language.ZhHant, () => Cells.Day(day)));
    Assert.Equal("", Cells.Day(null));
  }
}
