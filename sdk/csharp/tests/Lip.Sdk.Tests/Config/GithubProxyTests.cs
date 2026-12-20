using Flurl;
using Lip.Sdk.Config;
using GithubProxy = Lip.Sdk.Config.GithubProxyHelper;

namespace Lip.Sdk.Tests.Config;

/// github_proxy (protocol/config.toml.5.scd, "User configuration"): a GitHub request for the URL U
/// is sent to the URI, followed by "/" unless it ends with "/", followed by U.
public class GithubProxyTests {
  [Theory]
  [InlineData("https://github.com/LiteLDev/lip.git")]
  [InlineData("https://GitHub.com/LiteLDev/lip.git")]
  [InlineData("https://api.github.com/repos/LiteLDev/lip/releases")]
  [InlineData("https://codeload.github.com/LiteLDev/lip/zip/refs/tags/v1.0.0")]
  [InlineData("https://raw.githubusercontent.com/LiteLDev/lip/main/README.md")]
  [InlineData("https://release-assets.githubusercontent.com/x")]
  public void IsGithub_GithubHosts_IsTrue(string url) {
    Assert.True(GithubProxy.IsGithub(Url.Parse(url)));
  }

  [Theory]
  [InlineData("https://levimc.org/api/v5/mods/index.json")]
  [InlineData("https://notgithub.com/a")]
  [InlineData("https://github.com.example.com/a")]
  [InlineData("https://githubusercontent.com/a")]
  [InlineData("http://github.com/a")]
  public void IsGithub_OtherUrls_IsFalse(string url) {
    Assert.False(GithubProxy.IsGithub(Url.Parse(url)));
  }

  [Theory]
  [InlineData("https://proxy.example", "https://proxy.example/")]
  [InlineData("https://proxy.example/", "https://proxy.example/")]
  [InlineData("https://proxy.example/gh", "https://proxy.example/gh/")]
  [InlineData("https://proxy.example/github.com", "https://proxy.example/")]
  [InlineData("https://proxy.example/github.com/", "https://proxy.example/")]
  [InlineData("https://proxy.example/https://github.com", "https://proxy.example/")]
  [InlineData("https://proxy.example/https://github.com/", "https://proxy.example/")]
  [InlineData("https://proxy.example/gh/GitHub.com", "https://proxy.example/gh/")]
  public void Prefix_DropsAnEndingForGithubAndEndsWithSlash(string proxy, string expected) {
    Assert.Equal(expected, GithubProxy.Prefix(Url.Parse(proxy)));
  }

  [Theory]
  [InlineData(
      "https://proxy.example",
      "https://github.com/LiteLDev/lip.git/info/refs?service=git-upload-pack",
      "https://proxy.example/https://github.com/LiteLDev/lip.git/info/refs?service=git-upload-pack")]
  [InlineData(
      "https://proxy.example/github.com",
      "https://raw.githubusercontent.com/LiteLDev/lip/main/README.md",
      "https://proxy.example/https://raw.githubusercontent.com/LiteLDev/lip/main/README.md")]
  [InlineData(
      "https://proxy.example/gh/",
      "https://api.github.com/repos/LiteLDev/lip",
      "https://proxy.example/gh/https://api.github.com/repos/LiteLDev/lip")]
  public void Rewrite_GithubRequest_IsTheProxyFollowedByTheWholeUrl(
      string proxy, string url, string expected) {
    Assert.Equal(expected, GithubProxy.Rewrite(Url.Parse(proxy), Url.Parse(url))?.ToString());
  }

  [Fact]
  public void Rewrite_WithoutProxy_IsNull() {
    Assert.Null(GithubProxy.Rewrite(null, Url.Parse("https://github.com/a")));
  }

  [Fact]
  public void Rewrite_OtherHost_IsNull() {
    Assert.Null(GithubProxy.Rewrite(
        Url.Parse("https://proxy.example"),
        Url.Parse("https://levimc.org/api/v5/mc/bds/versions/index.json")));
  }

  [Theory]
  [InlineData("https://proxy.example", "https://github.com/a/b.git",
      "https://proxy.example/https://github.com/a/b.git")]
  [InlineData(null, "https://github.com/a/b.git", null)]
  [InlineData("", "https://github.com/a/b.git", null)]
  [InlineData("https://proxy.example", "https://levimc.org/api/v5/mods/index.json", null)]
  public void Rewrite_Strings_IsTheProxiedUrlOrNull(string? proxy, string url, string? expected) {
    Assert.Equal(expected, GithubProxy.Rewrite(proxy, url));
  }

  [Theory]
  [InlineData("", GithubProxy.Default)]
  [InlineData("   ", GithubProxy.Default)]
  [InlineData(" https://p.example/gh// ", "https://p.example/gh")]
  [InlineData("https://p.example/", "https://p.example")]
  [InlineData("http://p.example:8080/a/?x=1", "http://p.example:8080/a?x=1")]
  [InlineData("https://p.example", "https://p.example")]
  public void Normalize_ValidInput_IsTrimmedWithoutTrailingSlashes(string raw, string expected) {
    Assert.Equal(expected, GithubProxy.Normalize(raw));
  }

  [Theory]
  [InlineData("p.example")]
  [InlineData("ftp://p.example/")]
  [InlineData("file:///tmp/x")]
  [InlineData("/tmp/x")]
  [InlineData("https://")]
  [InlineData("https://p.example/a b")]
  [InlineData("http:/p.example/proxy/")]
  public void Normalize_InvalidInput_ThrowsWithTheErrorCode(string raw) {
    InvalidGithubProxyException ex =
        Assert.Throws<InvalidGithubProxyException>(() => GithubProxy.Normalize(raw));
    Assert.Equal("ERR_PKG_INVALID_GITHUB_PROXY", ex.Code);
    Assert.Equal(GithubProxy.ErrInvalid, ex.Message);
  }

  [Theory]
  [InlineData("", true)]
  [InlineData("https://p.example/", true)]
  [InlineData("C:\\proxy", false)]
  [InlineData("/proxy", false)]
  [InlineData("not a uri", false)]
  public void IsValid_EmptyOrAUri(string value, bool expected) {
    Assert.Equal(expected, GithubProxy.IsValid(value));
  }

  [Theory]
  [InlineData(null, "(not configured)")]
  [InlineData("", "(empty: GitHub is reached directly)")]
  [InlineData("https://user:token@p.example/secret?k=v", "https://p.example/...")]
  [InlineData("nonsense", "(a value that is not an absolute URL)")]
  public void Describe_ShowsOnlySchemeAndHost(string? value, string expected) {
    Assert.Equal(expected, GithubProxy.Describe(value));
  }

  [Theory]
  [InlineData(null, true, GithubProxy.Automatic)]
  [InlineData(null, false, "")]
  [InlineData("", true, "")]
  [InlineData("https://p.example", true, "https://p.example")]
  public void Effective_ConfiguredValueElseTheRegion(string? value, bool inChina, string expected) {
    bool asked = false;
    Assert.Equal(expected, GithubProxy.Effective(value, () => asked = inChina));
    Assert.Equal(value is null && inChina, asked);
  }
}
