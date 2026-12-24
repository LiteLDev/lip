using System.Collections.Concurrent;
using System.IO.Abstractions.TestingHelpers;
using System.Text.Json;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Tests.Tui;

namespace Lip.Cli.Tests;

/// The catalogue (protocol/lip-catalog.7.scd), verified against the shared fixtures in
/// tests/sdk/conformance/catalog/ and tests/sdk/conformance/mc/ (INV-SDK-001).
public sealed class CatalogConformanceTests {
  private static string PathOf(params string[] parts) =>
      Path.Join([AppContext.BaseDirectory, "conformance", .. parts]);

  private static JsonDocument ReadJson(params string[] parts) =>
      JsonDocument.Parse(File.ReadAllText(PathOf(parts)));

  private static string? StringOrNull(JsonElement element, string name) =>
      element.GetProperty(name).ValueKind == JsonValueKind.Null
          ? null
          : element.GetProperty(name).GetString();

  private static TheoryData<string, int> Cases(string[] path, string member) {
    TheoryData<string, int> data = [];
    using JsonDocument fixture = ReadJson(path);
    int index = 0;
    foreach (JsonElement item in fixture.RootElement.GetProperty(member).EnumerateArray()) {
      string name = item.TryGetProperty("description", out JsonElement d)
          ? d.GetString()!
          : item.GetProperty("file").GetString()!;
      data.Add(name, index++);
    }

    return data;
  }

  private static JsonElement Case(string[] path, string member, int index) {
    using JsonDocument fixture = ReadJson(path);
    return fixture.RootElement.GetProperty(member)[index].Clone();
  }

  public static TheoryData<string, int> OfferedCases() => Cases(["catalog", "offered.json"], "mods");

  public static TheoryData<string, int> CompatCases() => Cases(["catalog", "compat.json"], "server");

  public static TheoryData<string, int> HeatEdgeCases() => Cases(["catalog", "heat-edge.json"], "cases");

  public static TheoryData<string, int> InstallVariantCases() =>
      Cases(["catalog", "installvariant.json"], "cases");

  public static TheoryData<string, int> LoaderLookups() =>
      Cases(["catalog", "loaderlist.json"], "lookups");

  public static TheoryData<string, int> ClientVersionFiles() =>
      Cases(["mc", "clientversions.json"], "files");

  public static TheoryData<string, int> ClientVersionCases() =>
      Cases(["mc", "clientversions.json"], "cases");

  private static Task<Detail> ReadDetailFile(string file) {
    string json = File.ReadAllText(PathOf(["catalog", .. file.Split('/')]));
    CatalogClient client = TuiHarness.CreateCatalog(
        new MockFileSystem(), (_, _) => Task.FromResult(json));
    return client.DetailAsync("github.com/a/b", TestContext.Current.CancellationToken);
  }

  private static async Task<DetailVersion> ReadVersion(JsonElement version) {
    string json = $$"""{"id": "github.com/a/b", "versions": [{{version.GetRawText()}}]}""";
    CatalogClient client = TuiHarness.CreateCatalog(
        new MockFileSystem(), (_, _) => Task.FromResult(json));
    Detail detail = await client.DetailAsync("github.com/a/b", TestContext.Current.CancellationToken);
    return Assert.Single(detail.Versions);
  }

  /// tests/sdk/conformance/catalog/heat.json: popularity ranking (k, percentile, heat).
  [Fact]
  public void Ranks_AreThoseOfTheSharedFixture() {
    using JsonDocument fixture = ReadJson("catalog", "heat.json");
    JsonElement[] mods = [.. fixture.RootElement.GetProperty("mods").EnumerateArray()];

    IReadOnlyList<CatalogPopularity.Rank> ranks = CatalogPopularity.Ranks([
      .. mods.Select(mod => (
          mod.GetProperty("stars").GetInt64(),
          mod.TryGetProperty("downloads", out JsonElement d) ? d.GetInt64() : (long?)null)),
    ]);

    Assert.Equal(mods.Length, ranks.Count);
    for (int i = 0; i < mods.Length; i++) {
      string id = mods[i].GetProperty("id").GetString()!;
      Assert.True(mods[i].GetProperty("k").GetInt32() == ranks[i].Above, $"k of {id}");
      Assert.True(mods[i].GetProperty("percentile").GetDouble() == ranks[i].Percentile,
          $"percentile of {id}");
      Assert.True(mods[i].GetProperty("heat").GetInt64() == ranks[i].Heat, $"heat of {id}");
    }
  }

  /// tests/sdk/conformance/catalog/heat-edge.json: edge cases for reading stars, downloads, ids.
  [Theory]
  [MemberData(nameof(HeatEdgeCases))]
  public async Task Load_Mods_RankAsTheFixtureSays(string description, int index) {
    JsonElement item = Case(["catalog", "heat-edge.json"], "cases", index);
    string json = $$"""{"mods": {{item.GetProperty("mods").GetRawText()}}}""";
    CatalogClient client = TuiHarness.CreateCatalog(
        new MockFileSystem(), (_, _) => Task.FromResult(json));

    CatalogIndex indexDoc = await client.LoadAsync(
        refresh: true, TestContext.Current.CancellationToken);

    JsonElement[] ranks = [.. item.GetProperty("ranks").EnumerateArray()];
    Assert.True(
        ranks.Select(rank => rank.GetProperty("id").GetString()!)
            .SequenceEqual(indexDoc.Packages.Select(pkg => pkg.Identifier), StringComparer.Ordinal),
        $"{description}: got {string.Join(", ", indexDoc.Packages.Select(p => $"'{p.Identifier}'"))}");
    for (int i = 0; i < ranks.Length; i++) {
      Package pkg = indexDoc.Packages[i];
      string what = $"{description}: mod '{pkg.Identifier}'";
      Assert.True(
          (double)ranks[i].GetProperty("k").GetInt32() / ranks.Length == pkg.Percentile,
          $"{what}: k");
      Assert.True(ranks[i].GetProperty("percentile").GetDouble() == pkg.Percentile,
          $"{what}: percentile");
      Assert.True(ranks[i].GetProperty("heat").GetInt64() == pkg.Heat, $"{what}: heat {pkg.Heat}");
    }
  }

  /// tests/sdk/conformance/catalog/offered.json: offered variants for lip and launchers.
  [Theory]
  [MemberData(nameof(OfferedCases))]
  public async Task Detail_File_OffersTheVariantsTheFixtureSays(string description, int index) {
    JsonElement item = Case(["catalog", "offered.json"], "mods", index);
    Detail detail = await ReadDetailFile(item.GetProperty("file").GetString()!);

    JsonElement[] versions = [.. item.GetProperty("versions").EnumerateArray()];
    Assert.True(
        versions.Select(v => v.GetProperty("version").GetString()!)
            .SequenceEqual(detail.Versions.Select(v => v.Version), StringComparer.Ordinal),
        $"{description}: versions {string.Join(", ", detail.Versions.Select(v => v.Version))}");
    for (int i = 0; i < versions.Length; i++) {
      string[] expectedLip = [
        .. versions[i].GetProperty("lip").EnumerateArray().Select(v => v.GetString()!),
      ];
      IReadOnlyList<string> offeredLip = Catalog.OfferedVariants(
          detail.Versions[i], "server", "win-x64");
      Assert.True(
          expectedLip.SequenceEqual(offeredLip, StringComparer.Ordinal),
          $"{description}: {detail.Versions[i].Version} lip offers {string.Join(", ", offeredLip)}");

      foreach (JsonProperty platform in versions[i].GetProperty("launcher").EnumerateObject()) {
        IReadOnlyList<string> offeredLauncher = Catalog.OfferedVariants(
            detail.Versions[i], "client", platform.Name);
        Assert.True(
            platform.Value.EnumerateArray().Select(v => v.GetString()!)
                .SequenceEqual(offeredLauncher, StringComparer.Ordinal),
            $"{description}: {detail.Versions[i].Version} on {platform.Name} offers"
            + $" {string.Join(", ", offeredLauncher)}");
      }
    }

    CatalogDetail internalDetail = Catalog.ToInternal(detail);
    string? lipFirst = CatalogVariants.ChooseVariant(internalDetail, null, "server", "win-x64");
    Assert.True(
        item.GetProperty("latestVersion").GetString() == internalDetail.LatestVersion,
        $"{description}: latestVersion is {internalDetail.LatestVersion}");
    Assert.True(
        StringOrNull(item, "lipFirst") == lipFirst,
        $"{description}: lipFirst is '{lipFirst}'");
  }

  /// tests/sdk/conformance/catalog/compat.json: server compatibility.
  [Theory]
  [MemberData(nameof(CompatCases))]
  public async Task Fits_ServerVersion_MatchesFixture(string description, int index) {
    JsonElement item = Case(["catalog", "compat.json"], "server", index);
    DetailVersion version = await ReadVersion(item.GetProperty("version"));
    string? gameStr = StringOrNull(item, "game");
    GameVersion? game = gameStr is null
        ? null
        : new GameVersion(gameStr, gameStr, null, "", false);

    bool fits = Catalog.Fits(
        version, item.GetProperty("variant").GetString()!, game, StringOrNull(item, "loader"));

    Assert.True(item.GetProperty("fits").GetBoolean() == fits, description);
  }

  /// tests/sdk/conformance/catalog/installvariant.json: legacy client variant requests.
  [Theory]
  [MemberData(nameof(InstallVariantCases))]
  public async Task InstallVariant_AsksForTheVariantTheFixtureSays(string description, int index) {
    JsonElement item = Case(["catalog", "installvariant.json"], "cases", index);
    Detail detail = await ReadDetailFile(item.GetProperty("file").GetString()!);

    VariantRequest request = LegacyVariants.InstallVariant(
        Catalog.ToInternal(detail),
        item.GetProperty("version").GetString()!,
        item.GetProperty("variant").GetString()!);

    Assert.True(
        new VariantRequest(
            item.GetProperty("request").GetString()!, item.GetProperty("fallback").GetBoolean())
        == request,
        $"{description}: asks for {request}");
  }

  /// tests/sdk/conformance/catalog/loaderlist.json: LeviLamina loader list.
  [Fact]
  public async Task LoaderList_File_HasTheGamesTheFixtureSays() {
    using JsonDocument fixture = ReadJson("catalog", "loaderlist.json");
    Detail detail = await ReadDetailFile(fixture.RootElement.GetProperty("file").GetString()!);

    LoaderDb db = LoaderDb.Of(Catalog.ToInternal(detail));

    Dictionary<string, string[]> expected = fixture.RootElement.GetProperty("games")
        .EnumerateObject().ToDictionary(
            p => p.Name, p => p.Value.EnumerateArray().Select(v => v.GetString()!).ToArray());
    Assert.Equal(expected.Keys.Order(), db.Games.Keys.Order());
    foreach ((string game, string[] versions) in expected) {
      Assert.Equal(versions, db.Games[game]);
    }
  }

  [Theory]
  [MemberData(nameof(LoaderLookups))]
  public async Task LoaderList_Lookups_MatchFixture(string description, int index) {
    JsonElement item = Case(["catalog", "loaderlist.json"], "lookups", index);
    using JsonDocument fixture = ReadJson("catalog", "loaderlist.json");
    Detail detail = await ReadDetailFile(fixture.RootElement.GetProperty("file").GetString()!);

    IReadOnlyList<string> versions =
        LoaderDb.Of(Catalog.ToInternal(detail))
            .Versions(item.GetProperty("game").GetString()!);

    Assert.True(
        item.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!)
            .SequenceEqual(versions),
        $"{description}: {string.Join(", ", versions)}");
  }

  /// tests/sdk/conformance/catalog/versionlist.json: UI version lists read from mod files alone.
  [Fact]
  public async Task VersionList_Packages_ListTheirVersions() {
    using JsonDocument fixture = ReadJson("catalog", "versionlist.json");
    int count = 0;
    foreach (JsonElement c in fixture.RootElement.GetProperty("cases").EnumerateArray()) {
      count++;
      string id = c.GetProperty("id").GetString()!;
      ConcurrentQueue<string> urls = new();
      CatalogClient client = TuiHarness.CreateCatalog(new MockFileSystem(), (url, _) => {
        urls.Enqueue(url);
        string path = PathOf(["catalog", "mods", .. url[ModCatalogClient.BaseUrl.Length..].Split('/')]);
        return Task.FromResult(File.ReadAllText(path));
      });

      IReadOnlyList<string> versions = await client.VersionListAsync(
          id, TestContext.Current.CancellationToken);

      string[] want = [.. c.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!)];
      Assert.True(want.SequenceEqual(versions), $"{id}: {string.Join(", ", versions)}");
      Assert.Equal([c.GetProperty("url").GetString()!], urls);
    }

    Assert.True(count >= 6);
  }

  /// tests/sdk/conformance/mc/clientversions.json: real files and edge-case documents.
  [Theory]
  [MemberData(nameof(ClientVersionFiles))]
  public void ClientVersions_RealFile_MatchesFixture(string file, int index) {
    JsonElement item = Case(["mc", "clientversions.json"], "files", index);
    string json = File.ReadAllText(PathOf([.. file.Split('/')]));

    IReadOnlyList<GameVersionEntry> versions = GameVersionLists.Parse(
        "client", item.GetProperty("platform").GetString()!, json);

    AssertClientVersions(file, item.GetProperty("versions"), versions);
  }

  [Theory]
  [MemberData(nameof(ClientVersionCases))]
  public void ClientVersions_Document_MatchesFixture(string description, int index) {
    JsonElement item = Case(["mc", "clientversions.json"], "cases", index);

    IReadOnlyList<GameVersionEntry> versions = GameVersionLists.Parse(
        "client", item.GetProperty("platform").GetString()!,
        item.GetProperty("document").GetRawText());

    AssertClientVersions(description, item.GetProperty("versions"), versions);
  }

  private static void AssertClientVersions(
      string description, JsonElement expected, IReadOnlyList<GameVersionEntry> actual) {
    GameVersionEntry[] want = [
      .. expected.EnumerateArray().Select(v => new GameVersionEntry(
          v.GetProperty("version").GetString()!, v.GetProperty("preview").GetBoolean())),
    ];
    Assert.True(
        want.SequenceEqual(actual),
        $"{description}: read {string.Join(", ", actual.Select(v => $"{v.Version}{(v.Preview ? "*" : "")}"))}");
  }
}
