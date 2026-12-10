using Lip.Core.Mcmod;

namespace Lip.Core.Tests.Mcmod;

/// Links of the scheme levimc (protocol/lip-uri.md).
public class LipUriTests {
  [Theory]
  [InlineData(
      "levimc://install/github.com/IceBlcokMC/PLand?version=0.26.1&variant=headless",
      "github.com/IceBlcokMC/PLand", "0.26.1", "headless",
      "github.com/IceBlcokMC/PLand#headless@0.26.1")]
  [InlineData(
      "levimc://install/github.com/LiteLDev/LeviLamina", "github.com/LiteLDev/LeviLamina", null, "",
      "github.com/LiteLDev/LeviLamina")]
  // One '/' at the end, which a browser may add.
  [InlineData(
      "levimc://install/github.com/LiteLDev/LeviLamina/", "github.com/LiteLDev/LeviLamina", null,
      "", "github.com/LiteLDev/LeviLamina")]
  // The scheme and the action are compared ignoring case; the path keeps its case.
  [InlineData(
      "LEVIMC://Install/github.com/Owner/Repo?version=1.0.0", "github.com/Owner/Repo", "1.0.0", "",
      "github.com/Owner/Repo@1.0.0")]
  // Percent-encoded octets are decoded.
  [InlineData(
      "levimc://install/github.com%2Fa%2Fb%2Dc?variant=lua%2Fsub", "github.com/a/b-c", null,
      "lua/sub", "github.com/a/b-c#lua/sub")]
  // '+' is itself: the build metadata of a version.
  [InlineData(
      "levimc://install/github.com/a/b?version=1.0.0-rc.1%2Bbuild.5", "github.com/a/b",
      "1.0.0-rc.1+build.5", "", "github.com/a/b@1.0.0-rc.1+build.5")]
  [InlineData(
      "levimc://install/github.com/a/b?version=1.0.0+build", "github.com/a/b", "1.0.0+build", "",
      "github.com/a/b@1.0.0+build")]
  // Unknown parameters, empty values, empty parameters and the fragment are left out.
  [InlineData(
      "levimc://install/github.com/a/b?utm_source=web&&version=&variant=&x#frag", "github.com/a/b",
      null, "", "github.com/a/b")]
  [InlineData(
      "levimc://install/github.com/a/b?variant=client&ref=levimc.org", "github.com/a/b", null,
      "client", "github.com/a/b#client")]
  public void TryParse_ValidLink_ReturnsThePackage(
      string link, string modulePath, string? version, string variant, string argument) {
    Assert.True(LipUri.TryParse(link, out LipUri? uri, out string? error), error);

    Assert.Equal(LipUri.InstallAction, uri.Action);
    Assert.Equal(modulePath, uri.ModulePath);
    Assert.Equal(version, uri.Version);
    Assert.Equal(variant, uri.Variant);
    Assert.Equal(argument, uri.PackageArgument);
  }

  [Theory]
  // Not a link of lip.
  [InlineData("")]
  [InlineData("https://levimc.org/mods/github.com/a/b")]
  [InlineData("levimc:install/github.com/a/b")]
  [InlineData("levimcx://install/github.com/a/b")]
  // No action, or another one.
  [InlineData("levimc:///github.com/a/b")]
  [InlineData("levimc://uninstall/github.com/a/b")]
  [InlineData("levimc://run/github.com/a/b")]
  [InlineData("levimc://install@evil/github.com/a/b")]
  [InlineData("levimc://install:80/github.com/a/b")]
  // No package.
  [InlineData("levimc://install")]
  [InlineData("levimc://install/")]
  [InlineData("levimc://install//")]
  [InlineData("levimc://install?version=1.0.0")]
  // Not a remote repository: a URL, a local path, a shorthand, a ref in the path.
  [InlineData("levimc://install/https://evil.example/x.zip")]
  [InlineData("levimc://install/https%3A%2F%2Fevil.example%2Fx.zip")]
  [InlineData("levimc://install/file:///C:/x.zip")]
  [InlineData("levimc://install/C:%5CUsers%5Cx")]
  [InlineData("levimc://install/%2E%2E/%2E%2E/x")]
  [InlineData("levimc://install/../../github.com/a/b")]
  [InlineData("levimc://install/github.com/a/../b")]
  [InlineData("levimc://install/github.com/a/b/..")]
  [InlineData("levimc://install/github.com/a/b/.")]
  [InlineData("levimc://install/LeviLamina")]
  [InlineData("levimc://install/github.com/a/b@branch:x")]
  [InlineData("levimc://install/github.com/a/b%40branch:x")]
  [InlineData("levimc://install/github.com/a/b@1.0.0")]
  [InlineData("levimc://install/github.com/a/b%23lua")]
  [InlineData("levimc://install/github.com/a//b")]
  [InlineData("levimc://install/github.com/a/b//")]
  // The host of a module path is lowercase.
  [InlineData("levimc://install/GitHub.com/a/b")]
  // Characters that a URI does not allow, and percent-encodings that are not UTF-8 or of a
  // character that a module path does not allow.
  [InlineData("levimc://install/github.com/a/b c")]
  [InlineData("levimc://install/github.com/a/é")]
  [InlineData("levimc://install/github.com/a/%C3%A9")]
  [InlineData("levimc://install/github.com/a/%FF")]
  [InlineData("levimc://install/github.com/a/%zz")]
  [InlineData("levimc://install/github.com/a/b%")]
  [InlineData("levimc://install/github.com/a/b%00")]
  [InlineData("levimc://install/github.com/a/b%0A")]
  [InlineData("levimc://install/github.com/a/b\n")]
  [InlineData("levimc://install/github.com/a/b\"")]
  [InlineData("levimc://install/github.com/a/b\" --other")]
  // A version that is not strict SemVer: a ref, a leading v, a partial version.
  [InlineData("levimc://install/github.com/a/b?version=branch:main")]
  [InlineData("levimc://install/github.com/a/b?version=branch%3Amain")]
  [InlineData("levimc://install/github.com/a/b?version=tag:v1")]
  [InlineData("levimc://install/github.com/a/b?version=rev:0123456789abcdef0123456789abcdef01234567")]
  [InlineData("levimc://install/github.com/a/b?version=v1.0.0")]
  [InlineData("levimc://install/github.com/a/b?version=1.0")]
  [InlineData("levimc://install/github.com/a/b?version=latest")]
  [InlineData("levimc://install/github.com/a/b?version=https://evil.example/x.zip")]
  [InlineData("levimc://install/github.com/a/b?version=1.0.0%0A")]
  // A variant that Ref does not allow.
  [InlineData("levimc://install/github.com/a/b?variant=Client")]
  [InlineData("levimc://install/github.com/a/b?variant=a/b/c")]
  [InlineData("levimc://install/github.com/a/b?variant=..")]
  [InlineData("levimc://install/github.com/a/b?variant=x%23y")]
  // A parameter given twice.
  [InlineData("levimc://install/github.com/a/b?version=1.0.0&version=2.0.0")]
  [InlineData("levimc://install/github.com/a/b?variant=a&variant=b")]
  [InlineData("levimc://install/github.com/a/b?side=client&side=server")]
  // A side other than server and client.
  [InlineData("levimc://install/github.com/a/b?side=")]
  [InlineData("levimc://install/github.com/a/b?side=Client")]
  [InlineData("levimc://install/github.com/a/b?side=both")]
  // The scheme of lip before levimc.
  [InlineData("lip://install/github.com/a/b")]
  // A query that is not UTF-8.
  [InlineData("levimc://install/github.com/a/b?version=%FF")]
  public void TryParse_InvalidLink_ReturnsWhy(string link) {
    Assert.False(LipUri.TryParse(link, out LipUri? uri, out string? error));

    Assert.Null(uri);
    Assert.False(string.IsNullOrEmpty(error));
  }

  [Theory]
  [InlineData("levimc://install/github.com/a/b", null, false)]
  [InlineData("levimc://install/github.com/a/b?side=server", "server", false)]
  [InlineData("levimc://install/github.com/a/b?variant=lua&side=client", "client", true)]
  public void TryParse_Side_IsRead(string link, string? side, bool forClient) {
    Assert.True(LipUri.TryParse(link, out LipUri? uri, out string? error), error);

    Assert.Equal(side, uri.Side);
    Assert.Equal(forClient, uri.IsForClient);
    Assert.DoesNotContain("side", uri.PackageArgument);
  }

  [Fact]
  public void TryParse_TooLongLink_IsInvalid() {
    string link = "levimc://install/github.com/a/" + new string('b', LipUri.MaxLength);

    Assert.False(LipUri.TryParse(link, out _, out string? error));
    Assert.Contains($"{LipUri.MaxLength}", error);
  }

  [Fact]
  public void TryParse_VersionWithLeadingV_SaysToDropIt() {
    Assert.False(LipUri.TryParse(
        "levimc://install/github.com/a/b?version=v1.2.3", out _, out string? error));

    Assert.Contains("'1.2.3'", error);
  }

  [Fact]
  public void TryParse_UnknownAction_NamesIt() {
    Assert.False(LipUri.TryParse("levimc://uninstall/github.com/a/b", out _, out string? error));

    Assert.Contains("'uninstall'", error);
  }

  [Fact]
  public void Parse_InvalidLink_ThrowsFormatException() {
    FormatException ex = Assert.Throws<FormatException>(() => LipUri.Parse("levimc://install/"));

    Assert.Contains("'levimc://install/'", ex.Message);
  }
}
