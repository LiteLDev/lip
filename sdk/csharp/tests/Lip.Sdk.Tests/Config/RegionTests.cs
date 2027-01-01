using Lip.Sdk.Internal.Config;

namespace Lip.Sdk.Tests.Config;

/// The region rule (protocol/config.toml.5.scd, "Region"), from the time zone and the locales that
/// the host gives.
public class RegionTests {
  [Theory]
  [InlineData("Asia/Shanghai", true)]
  [InlineData("ASIA/URUMQI", true)]
  [InlineData("PRC", true)]
  [InlineData("China Standard Time", true)]
  [InlineData(" Asia/Shanghai", false)]
  [InlineData("Asia/Hong_Kong", false)]
  [InlineData("Asia/Taipei", false)]
  [InlineData(null, false)]
  public void IsMainlandChinaTimeZone(string? timeZone, bool expected) =>
      Assert.Equal(expected, Region.IsMainlandChinaTimeZone(timeZone));

  [Theory]
  [InlineData("zh_CN.UTF-8", true)]
  [InlineData("en_CN", true)]
  [InlineData("zh-Hans-CN", true)]
  [InlineData("zh", true)]
  [InlineData("zh_CN@calendar=chinese", true)]
  [InlineData("zh-Hans", false)]
  [InlineData("zh_TW", false)]
  [InlineData("zh-HK", false)]
  [InlineData("C", false)]
  [InlineData("", false)]
  [InlineData("CN", false)]
  [InlineData(null, false)]
  public void LocaleSaysMainlandChina(string? locale, bool expected) =>
      Assert.Equal(expected, Region.LocaleSaysMainlandChina(locale));

  [Fact]
  public void IsMainlandChina_EitherIsEnough() {
    Assert.True(Region.IsMainlandChina("Asia/Shanghai", []));
    Assert.True(Region.IsMainlandChina("Europe/Berlin", ["de_DE", "zh_CN"]));
    Assert.False(Region.IsMainlandChina(null, ["de_DE", "zh_TW"]));
  }
}
