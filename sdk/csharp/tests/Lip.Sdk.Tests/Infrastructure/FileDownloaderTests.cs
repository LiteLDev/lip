using System.IO.Abstractions.TestingHelpers;
using System.Text;
using Flurl;
using Flurl.Http.Testing;
using Lip.Sdk.Internal.Infrastructure;
using Moq;

namespace Lip.Sdk.Tests.Infrastructure;

/// github_proxy for every download (protocol/config.toml.5.scd, "User configuration"): a request to
/// GitHub goes through the proxy first, then directly when that fails.
public class FileDownloaderTests {
  private const string GithubUrl = "https://github.com/owner/repo/releases/download/v1/a.zip";
  private const string ProxiedUrl =
      "https://proxy.example/gh/https://github.com/owner/repo/releases/download/v1/a.zip";

  private static readonly Url s_proxy = Url.Parse("https://proxy.example/gh");

  private readonly MockFileSystem _fs = new();

  private static FileDownloader Create(Url? proxy, long segmentedFrom = 8 << 20) {
    Mock<IUserInteraction> ui = new();
    ui.Setup(u => u.RunWithProgress(It.IsAny<string>(), It.IsAny<Func<IProgress<double>, Task>>()))
        .Returns((string _, Func<IProgress<double>, Task> action) =>
            action(new Progress<double>()));
    return new(ui.Object, proxy, segmentedFrom: segmentedFrom);
  }

  [Fact]
  public async Task DownloadFile_GithubUrlWithProxy_DownloadsThroughTheProxy() {
    using HttpTest http = new();
    http.ForCallsTo(ProxiedUrl).RespondWith("proxied");

    await Create(s_proxy).DownloadFile(GithubUrl, _fs.FileInfo.New("/a.zip"));

    Assert.Equal("proxied", _fs.File.ReadAllText("/a.zip"));
    http.ShouldHaveCalled(ProxiedUrl).Times(1);
    http.ShouldNotHaveCalled(GithubUrl);
  }

  [Fact]
  public async Task DownloadFile_ProxyFails_DownloadsDirectly() {
    using HttpTest http = new();
    http.ForCallsTo(ProxiedUrl).RespondWith("bad gateway", 502);
    http.ForCallsTo(GithubUrl).RespondWith("direct");

    await Create(s_proxy).DownloadFile(GithubUrl, _fs.FileInfo.New("/a.zip"));

    Assert.Equal("direct", _fs.File.ReadAllText("/a.zip"));
  }

  [Fact]
  public async Task DownloadFile_ProxyServesWhatValidateRejects_DownloadsDirectly() {
    using HttpTest http = new();
    http.ForCallsTo(ProxiedUrl).RespondWith("<html>error</html>");
    http.ForCallsTo(GithubUrl).RespondWith("direct");
    List<string> validated = [];

    await Create(s_proxy).DownloadFile(GithubUrl, _fs.FileInfo.New("/a.zip"), url => {
      validated.Add(url.ToString());
      if (_fs.File.ReadAllText("/a.zip") != "direct") {
        throw new InvalidDataException("not the file");
      }
    });

    Assert.Equal("direct", _fs.File.ReadAllText("/a.zip"));
    Assert.Equal([ProxiedUrl, GithubUrl], validated);
  }

  [Fact]
  public async Task DownloadFile_ProxyAndGithubFail_ThrowsWithBothFailures() {
    using HttpTest http = new();
    http.RespondWith("not found", 404);

    HttpRequestException ex = await Assert.ThrowsAsync<HttpRequestException>(
        () => Create(s_proxy).DownloadFile(GithubUrl, _fs.FileInfo.New("/a.zip")));

    Assert.Contains("neither through the GitHub proxy", ex.Message);
    Assert.Equal(2, Assert.IsType<AggregateException>(ex.InnerException).InnerExceptions.Count);
  }

  [Fact]
  public async Task DownloadFile_OtherHostWithProxy_DownloadsDirectly() {
    using HttpTest http = new();
    http.RespondWith("direct");

    await Create(s_proxy).DownloadFile(
        "https://example.com/a.zip", _fs.FileInfo.New("/a.zip"));

    http.ShouldHaveCalled("https://example.com/a.zip").Times(1);
    http.ShouldNotHaveCalled("https://proxy.example/*");
  }

  [Fact]
  public async Task DownloadFile_NoProxy_DownloadsDirectlyOnly() {
    using HttpTest http = new();
    http.RespondWith("not found", 404);

    HttpRequestException ex = await Assert.ThrowsAsync<HttpRequestException>(
        () => Create(null).DownloadFile(GithubUrl, _fs.FileInfo.New("/a.zip")));

    Assert.Equal(System.Net.HttpStatusCode.NotFound, ex.StatusCode);
    http.ShouldHaveCalled(GithubUrl).Times(1);
  }

  [Fact]
  public async Task Download_ProxyFails_ReturnsWhatGithubServes() {
    using HttpTest http = new();
    http.ForCallsTo(ProxiedUrl).RespondWith("bad gateway", 502);
    http.ForCallsTo(GithubUrl).RespondWith("direct");

    byte[] content = await Create(s_proxy).Download(GithubUrl);

    Assert.Equal("direct", Encoding.UTF8.GetString(content));
  }

  [Fact]
  public async Task Download_Direct_NeverUsesTheProxy() {
    using HttpTest http = new();
    http.RespondWith("direct");

    byte[] content = await Create(s_proxy).Download(GithubUrl, direct: true);

    Assert.Equal("direct", Encoding.UTF8.GetString(content));
    http.ShouldNotHaveCalled("https://proxy.example/*");
  }

  #region Ranges

  private const string Body = "0123456789ABCDEFGHIJKLMN";
  private const string Located = "https://objects.example/a.zip";

  /// A server at Located that accepts byte ranges, as the GitHub one redirected to does.
  private static void ServeRanges(
      HttpTest http, bool givesRanges = true, int? failing = null, bool acceptsRanges = true) {
    for (int i = 0; i < FileDownloader.Segments; i++) {
      int from = i * 3;
      int to = from + 2;
      FilteredHttpTestSetup range =
          http.ForCallsTo(Located).WithHeader("Range", $"bytes={from}-{to}");
      if (i == failing) {
        range.RespondWith("", 500);
      } else if (givesRanges) {
        range.RespondWith(Body[from..(to + 1)], 206, new {
          Content_Range = $"bytes {from}-{to}/{Body.Length}",
        });
      } else {
        range.RespondWith(Body, 200, new { Accept_Ranges = "bytes" });
      }
    }

    http.ForCallsTo(Located).WithoutHeader("Range").RespondWith(
        Body, 200, acceptsRanges ? new { Accept_Ranges = "bytes" } : new { Accept_Ranges = "none" });
  }

  [Fact]
  public async Task DownloadFile_LargeBodyOfAServerThatGivesRanges_DownloadsTheRangesAtOnce() {
    using HttpTest http = new();
    ServeRanges(http);

    await Create(null, segmentedFrom: 16).DownloadFile(Located, _fs.FileInfo.New("/a.zip"));

    Assert.Equal(Body, _fs.File.ReadAllText("/a.zip"));
    http.ShouldHaveCalled(Located).WithHeader("Range").Times(FileDownloader.Segments);
  }

  [Fact]
  public async Task Download_ServerThatDoesNotGiveTheRangeAsked_DownloadsTheBodyAgainWhole() {
    using HttpTest http = new();
    ServeRanges(http, givesRanges: false);

    byte[] body = await Create(null, segmentedFrom: 16).Download(Located);

    Assert.Equal(Body, Encoding.UTF8.GetString(body));
    http.ShouldHaveCalled(Located).WithoutHeader("Range").Times(2);
  }

  [Fact]
  public async Task DownloadFile_RangeThatFails_DownloadsTheBodyAgainWhole() {
    using HttpTest http = new();
    ServeRanges(http, failing: 5);

    await Create(null, segmentedFrom: 16).DownloadFile(Located, _fs.FileInfo.New("/a.zip"));

    Assert.Equal(Body, _fs.File.ReadAllText("/a.zip"));
    http.ShouldHaveCalled(Located).WithoutHeader("Range").Times(2);
  }

  [Fact]
  public async Task DownloadFile_LargeBodyOfAServerThatDoesNotAcceptRanges_IsDownloadedWhole() {
    using HttpTest http = new();
    ServeRanges(http, acceptsRanges: false);

    await Create(null, segmentedFrom: 16).DownloadFile(Located, _fs.FileInfo.New("/a.zip"));

    Assert.Equal(Body, _fs.File.ReadAllText("/a.zip"));
    Assert.DoesNotContain(http.CallLog, call => call.Request.Headers.Contains("Range"));
  }

  [Fact]
  public async Task DownloadFile_BodySmallerThanTheThreshold_IsDownloadedWhole() {
    using HttpTest http = new();
    ServeRanges(http);

    await Create(null).DownloadFile(Located, _fs.FileInfo.New("/a.zip"));

    Assert.Equal(Body, _fs.File.ReadAllText("/a.zip"));
    Assert.DoesNotContain(http.CallLog, call => call.Request.Headers.Contains("Range"));
  }

  #endregion
}
