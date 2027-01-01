using Lip.Cli.Host;

namespace Lip.Cli.Tests.Host;

/// The proxy that the environment variables name (protocol/lip.1.scd, ENVIRONMENT).
public class EnvironmentProxyTests {
  /// variables is "name=value" separated by '|'.
  private static string? For(string variables, string url) {
    Dictionary<string, string> values = variables
        .Split('|', StringSplitOptions.RemoveEmptyEntries)
        .Select(variable => variable.Split('=', 2))
        .ToDictionary(pair => pair[0], pair => pair[1]);
    return EnvironmentProxy.For(new Uri(url), name => values.GetValueOrDefault(name))?.OriginalString;
  }

  [Theory]
  [InlineData("")]
  [InlineData("no_proxy=*")]
  [InlineData("http_proxy=|HTTPS_PROXY=")]
  [InlineData("http_proxy=ftp://p:21|all_proxy=file:///x")]
  [InlineData("http_proxy=   ")]
  [InlineData("HTTP_PROXY=u:1|GATEWAY_INTERFACE=CGI/1.1")]
  public void NoProxyNamed_IsDirect(string variables) {
    Assert.Null(For(variables, "http://example.com/"));
  }

  [Theory]
  [InlineData("http_proxy=h:1|https_proxy=http://s:2|all_proxy=socks5://a:3", "http://x/", "http://h:1")]
  [InlineData("http_proxy=h:1|https_proxy=http://s:2|all_proxy=socks5://a:3", "https://x/", "http://s:2")]
  [InlineData("all_proxy=socks5h://a:3", "http://x/", "socks5h://a:3")]
  [InlineData("all_proxy=socks5h://a:3", "https://x/", "socks5h://a:3")]
  [InlineData("http_proxy=h:1", "https://x/", null)]
  [InlineData("https_proxy=l:1|HTTPS_PROXY=u:2", "https://x/", "http://l:1")]
  [InlineData("https_proxy=|HTTPS_PROXY=u:2", "https://x/", "http://u:2")]
  [InlineData("http_proxy=|HTTP_PROXY=u:3", "http://x/", "http://u:3")]
  [InlineData("http_proxy=l:1|GATEWAY_INTERFACE=CGI/1.1", "http://x/", "http://l:1")]
  public void Proxy_IsThatOfTheScheme(string variables, string url, string? expected) {
    Assert.Equal(expected, For(variables, url));
  }

  [Theory]
  [InlineData("example.com", true)]
  [InlineData("a.EXAMPLE.com", true)]
  [InlineData("notexample.com", false)]
  [InlineData("dot.org", true)]
  [InlineData("a.dot.org", true)]
  [InlineData("xdot.org", false)]
  [InlineData("star.net", true)]
  [InlineData("a.star.net", true)]
  [InlineData("localhost", true)]
  [InlineData("b\u00fccher.de", true)]
  [InlineData("other.com", false)]
  public void NoProxy_MatchesHostsAndDomains(string host, bool direct) {
    const string variables =
        "all_proxy=p:1|no_proxy= example.com , .dot.org,*.star.net,,LOCALHOST,xn--bcher-kva.de";

    Assert.Equal(direct ? null : "http://p:1", For(variables, $"http://{host}/"));
  }
}
