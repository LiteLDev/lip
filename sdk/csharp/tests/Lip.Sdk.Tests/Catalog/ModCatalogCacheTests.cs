using System.IO.Abstractions.TestingHelpers;
using Lip.Sdk.Catalog;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Services;

namespace Lip.Sdk.Tests.Catalog;

/// The catalogue in the cache: fresh for ten minutes, then revalidated, and read however old
/// when the network fails (prot/lip-tui.1.scd, "Catalogue").
public class ModCatalogCacheTests {
  private const string Index = """{"mods": [{"id": "github.com/a/b", "name": "B"}]}""";
  private static readonly string _url = ModCatalogClient.BaseUrl + "index.json";

  private readonly MockFileSystem _fs = new();
  private DateTimeOffset _now = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
  private readonly List<(string? ETag, string? LastModified)> _requests = [];
  private Func<CatalogResponse> _answer = () => new(200, Index, "\"v1\"", "Wed, 09 Dec 2026 00:00:00 GMT");

  /// A new client, as a new start of the interface makes, over the same cache.
  private ModCatalogClient Client() => new(
      cache: new CacheService(_fs, new SilentUserInteraction()),
      fetch: (url, etag, lastModified, _) => {
        Assert.Equal(_url, url);
        _requests.Add((etag, lastModified));
        return Task.FromResult(_answer());
      },
      now: () => _now);

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Index_IsKeptInTheCache_AndFreshForTenMinutes() {
    Assert.Equal("B", Assert.Single((await Client().GetIndexAsync(Token)).Mods).Name);
    Assert.True(_fs.File.Exists(Path.Join(LipDirectories.Cache, CacheKeys.Http(_url))));
    Assert.True(_fs.File.Exists(Path.Join(LipDirectories.Cache, CacheKeys.HttpMeta(_url))));

    _now += TimeSpan.FromMinutes(9);
    Assert.Equal("B", Assert.Single((await Client().GetIndexAsync(Token)).Mods).Name);

    Assert.Equal([(null, null)], _requests);
  }

  [Fact]
  public async Task Index_OlderThanTenMinutes_IsRevalidated_And304KeepsIt() {
    await Client().GetIndexAsync(Token);
    _now += TimeSpan.FromMinutes(11);
    _answer = () => new(304);

    Assert.Equal("B", Assert.Single((await Client().GetIndexAsync(Token)).Mods).Name);
    Assert.Equal(("\"v1\"", "Wed, 09 Dec 2026 00:00:00 GMT"), _requests[1]);

    // The 304 made it fresh again.
    _now += TimeSpan.FromMinutes(5);
    await Client().GetIndexAsync(Token);
    Assert.Equal(2, _requests.Count);
  }

  [Fact]
  public async Task Index_Changed_IsReplaced() {
    await Client().GetIndexAsync(Token);
    _now += TimeSpan.FromMinutes(11);
    _answer = () => new(200, """{"mods": [{"id": "github.com/a/c", "name": "C"}]}""", "\"v2\"");

    Assert.Equal("C", Assert.Single((await Client().GetIndexAsync(Token)).Mods).Name);
    _now += TimeSpan.FromMinutes(11);
    _answer = () => new(304);
    Assert.Equal("C", Assert.Single((await Client().GetIndexAsync(Token)).Mods).Name);
    Assert.Equal(("\"v2\"", (string?)null), _requests[2]);
  }

  [Fact]
  public async Task Index_WhenTheNetworkFails_IsReadFromTheCacheHoweverOld() {
    await Client().GetIndexAsync(Token);
    _now += TimeSpan.FromDays(30);
    _answer = () => throw new HttpRequestException("offline");

    Assert.Equal("B", Assert.Single((await Client().GetIndexAsync(Token)).Mods).Name);
  }

  [Fact]
  public async Task Index_WithoutCacheAndNetwork_IsUnavailable() {
    _answer = () => throw new HttpRequestException("offline");

    await Assert.ThrowsAsync<CatalogUnavailableException>(() => Client().GetIndexAsync(Token));
  }

  [Fact]
  public async Task Meta_OfAnotherBody_IsNotUsed() {
    await Client().GetIndexAsync(Token);
    // Another process wrote another body; the meta entry no longer describes it.
    _fs.File.WriteAllText(Path.Join(LipDirectories.Cache, CacheKeys.Http(_url)), """{"mods": []}""");

    await Client().GetIndexAsync(Token);

    Assert.Equal((null, null), _requests[1]);
  }
}
