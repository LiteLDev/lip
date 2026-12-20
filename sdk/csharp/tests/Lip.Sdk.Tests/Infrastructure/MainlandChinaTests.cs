using Lip.Sdk.Infrastructure;

namespace Lip.Sdk.Tests.Infrastructure;

/// The region rule (protocol/config.toml.5.scd, "Region").
public class MainlandChinaTests {
  [Theory]
  [InlineData("Asia/Shanghai", true)]
  [InlineData("asia/urumqi", true)]
  [InlineData("PRC", true)]
  [InlineData("China Standard Time", true)]
  [InlineData("Asia/Hong_Kong", false)]
  [InlineData("Asia/Taipei", false)]
  [InlineData("Asia/Singapore", false)]
  [InlineData(null, false)]
  public void IsTimeZone(string? id, bool expected) =>
      Assert.Equal(expected, MainlandChina.IsTimeZone(id));

  [Theory]
  [InlineData("zh_CN.UTF-8", true)]
  [InlineData("zh-CN", true)]
  [InlineData("zh-Hans-CN", true)]
  [InlineData("en_CN", true)]
  [InlineData("zh", true)]
  [InlineData("ZH.UTF-8", true)]
  [InlineData("zh-Hans", false)]
  [InlineData("zh_TW.UTF-8", false)]
  [InlineData("zh-HK", false)]
  [InlineData("en_US.UTF-8", false)]
  [InlineData("C", false)]
  [InlineData("", false)]
  [InlineData(null, false)]
  public void IsLocale(string? locale, bool expected) =>
      Assert.Equal(expected, MainlandChina.IsLocale(locale));

  [Fact]
  public void Detect_TimeZoneOrALocale() {
    Assert.True(MainlandChina.Detect("Asia/Shanghai", ["en_US"]));
    Assert.True(MainlandChina.Detect("Europe/Berlin", [null, "zh_CN.UTF-8"]));
    Assert.False(MainlandChina.Detect("Europe/Berlin", ["de_DE", "zh_TW"]));
  }
}
