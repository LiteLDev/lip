using System.Text.Json.Nodes;
using Lip.Sdk.Catalog;
using CurseForgeFeed = Lip.Sdk.CurseForge.InternalCurseForgeFeed;

namespace Lip.Sdk.Tests.Catalog;

/// The projects of CurseForge in Resources (prot/lip-tui.1.scd, "CurseForge").
public class CurseForgeCatalogTests {
  private const string Classes =
      "https://api.curseforge.com/v1/categories?gameId=78022&classesOnly=true";

  private readonly Dictionary<string, string> _api = new() {
    [Classes] = """
        {"data": [
          {"id": 1, "slug": "addons", "isClass": true},
          {"id": 2, "slug": "skins", "isClass": true},
          {"id": 3, "slug": "maps", "isClass": true}
        ]}
        """,
  };

  private readonly List<string> _urls = [];

  private CurseForgeCatalogClient Client() => new((url, _) => {
    _urls.Add(url);
    return _api.TryGetValue(url, out string? text)
        ? Task.FromResult(text)
        : throw new HttpRequestException($"404 {url}");
  });

  private static string Search(int index, string search = "", int field = 2) =>
      $"https://api.curseforge.com/v1/mods/search?gameId=78022&sortField={field}&sortOrder=desc"
      + $"&index={index}&pageSize=50" + (search.Length == 0 ? "" : "&searchFilter=" + search);

  /// A project of a page of the search API.
  private static JsonObject Project(
      long id, int classId = 1, string file = "a.mcaddon", string game = "26.60") =>
      new() {
        ["id"] = id,
        ["name"] = $"P{id}",
        ["summary"] = $"Project {id}",
        ["classId"] = classId,
        ["downloadCount"] = 1000 - id,
        ["authors"] = new JsonArray(new JsonObject { ["name"] = "Author" }),
        ["categories"] = new JsonArray(new JsonObject { ["slug"] = "magic" }),
        ["links"] = new JsonObject { ["websiteUrl"] = $"https://www.curseforge.com/p/{id}" },
        ["dateModified"] = "2026-10-01T00:00:00Z",
        ["dateCreated"] = "2025-10-01T00:00:00Z",
        ["latestFilesIndexes"] = new JsonArray(
            new JsonObject { ["filename"] = file, ["gameVersion"] = game }),
      };

  private static string Page(int total, params JsonObject[] projects) => new JsonObject {
    ["data"] = new JsonArray([.. projects]),
    ["pagination"] = new JsonObject { ["totalCount"] = total },
  }.ToJsonString();

  [Fact]
  public async Task Feed_ListsTheInstallableProjectsOfTheClassesOfAServer() {
    JsonObject[] page = [
      Project(1),
      Project(2, classId: 2),                  // a skin
      Project(3, classId: 3, file: "w.mcworld", game: "1.21.130"),
      Project(4, file: "a.zip"),               // nothing installable
      .. Enumerable.Range(5, 46).Select(i => Project(i)),
    ];
    _api[Search(0)] = Page(200, page);
    CurseForgeFeed feed = Client().Feed("", CatalogSort.Popularity);

    await feed.ReadNextAsync(TestContext.Current.CancellationToken);

    CurseForgeListing listing = feed.Listing;
    Assert.Equal(
        ["curseforge.com/1", "curseforge.com/3", "curseforge.com/5"],
        listing.Mods.Take(3).Select(mod => mod.Id));
    Assert.False(listing.Exhausted);

    CatalogMod first = listing.Mods[0];
    Assert.Equal(CatalogSource.CurseForge, first.Source);
    Assert.Equal("P1", first.Name);
    Assert.Equal("Project 1", first.Description);
    Assert.Equal("Author", first.Owner);
    Assert.Equal(999, first.Downloads);
    // A project of CurseForge has no stars, so no heat.
    Assert.Equal(0, first.Heat);
    Assert.Equal(["magic"], first.Tags);
    Assert.Equal(["1.26.60"], first.GameVersions);
    Assert.Equal(["1.21.130"], listing.Mods[1].GameVersions);
    Assert.True(first.RunsOn("server"));
    Assert.Equal("https://www.curseforge.com/p/1", first.Url);
  }

  [Fact]
  public async Task Feed_ReadsAPageAtATime_UntilAShortOne() {
    _api[Search(0, "money")] = Page(60, [.. Enumerable.Range(1, 50).Select(i => Project(i))]);
    _api[Search(50, "money")] = Page(60, [.. Enumerable.Range(51, 10).Select(i => Project(i))]);
    CurseForgeCatalogClient client = Client();
    CurseForgeFeed feed = client.Feed(" money ", CatalogSort.Relevance);

    await feed.ReadNextAsync(TestContext.Current.CancellationToken);
    await feed.ReadNextAsync(TestContext.Current.CancellationToken);
    await feed.ReadNextAsync(TestContext.Current.CancellationToken);

    Assert.Equal(60, feed.Listing.Mods.Count);
    Assert.True(feed.Listing.Exhausted);
    // The classes once, then a page each; nothing after the last one.
    Assert.Equal([Classes, Search(0, "money"), Search(50, "money")], _urls);
    // The same search in the same order is the same feed; Relevance reads that of Popularity.
    Assert.Same(feed, client.Feed("money", CatalogSort.Popularity));
    Assert.NotSame(feed, client.Feed("money", CatalogSort.Updated));
  }

  [Fact]
  public async Task Feed_PageThatCannotBeRead_IsUnavailable_AndReadAgain() {
    CurseForgeFeed feed = Client().Feed("", CatalogSort.Updated);

    await Assert.ThrowsAsync<CatalogUnavailableException>(
        () => feed.ReadNextAsync(TestContext.Current.CancellationToken));
    _api[Search(0, field: 3)] = Page(1, Project(1));
    await feed.ReadNextAsync(TestContext.Current.CancellationToken);

    Assert.Single(feed.Listing.Mods);
    Assert.True(feed.Listing.Exhausted);
    Assert.Equal(new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), feed.Listing.Mods[0].Updated);
  }

  [Fact]
  public async Task GetDetail_GivesTheInstallableFilesAsVersions() {
    _api["https://api.curseforge.com/v1/mods/7"] =
        """{"data": {"id": 7, "gameId": 78022, "name": "P7"}}""";
    _api["https://api.curseforge.com/v1/mods/7/files?index=0&pageSize=50"] = """
        {"data": [
          {"id": 70, "isAvailable": true, "fileName": "a.mcaddon", "releaseType": 1,
           "downloadUrl": "https://edge.forgecdn.net/files/70/a.mcaddon",
           "gameVersions": ["26.60"], "dependencies": [{"modId": 8, "relationType": 3}]},
          {"id": 71, "isAvailable": true, "fileName": "a.mcaddon", "releaseType": 2,
           "downloadUrl": "https://edge.forgecdn.net/files/71/a.mcaddon"},
          {"id": 72, "isAvailable": true, "fileName": "a.zip", "releaseType": 1,
           "downloadUrl": "https://edge.forgecdn.net/files/72/a.zip"}
        ]}
        """;
    _api["https://api.curseforge.com/v1/mods/7/description"] =
        """{"data": "<p>Hello &amp; <b>welcome</b></p><p>Second</p>"}""";

    CatalogDetail detail = await Client().GetDetailAsync(
        "curseforge.com/7", TestContext.Current.CancellationToken);

    Assert.Equal(["71.0.0-beta", "70.0.0"], detail.Versions.Select(v => v.Version));
    // The latest is the newest that is not a prerelease.
    Assert.Equal("70.0.0", detail.LatestVersion);
    Assert.True(detail.Versions[0].Prerelease);
    CatalogBuild build = Assert.Single(detail.Versions[1].ServerBuilds(""));
    Assert.Equal("win-x64", build.Platform);
    Assert.Equal("*", build.Dependencies["curseforge.com/8"]);
    Assert.Equal(">=1.26.60 <1.26.70", build.Dependencies["github.com/LiteLDev/minecraft"]);
    Assert.Equal("Hello & welcome\nSecond", detail.Readme("en"));
  }

  [Fact]
  public void Available_WithAReader_IsTrue() =>
      Assert.True(new CurseForgeCatalogClient((_, _) => Task.FromResult("")).Available);

  // The SDK has no API key of its own: the program gives it one.
  [Fact]
  public void Available_WithAnApiKey_IsTrue() =>
      Assert.True(new CurseForgeCatalogClient(apiKey: "key").Available);

  [Fact]
  public async Task Feed_WithoutAnApiKey_IsUnavailable() {
    CurseForgeCatalogClient client = new(apiKey: "");

    Assert.False(client.Available);
    await Assert.ThrowsAsync<CatalogUnavailableException>(
        () => client.GetDetailAsync("curseforge.com/7", TestContext.Current.CancellationToken));
  }
}
