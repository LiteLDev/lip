using System.Text.Json;
using Lip.Sdk.Catalog;

namespace Lip.Sdk.Tests.Catalog;

/// What a launcher reads of the catalogue (prot/lip-catalog.7.scd), verified against
/// conformance/mc/clientversions.json ("Versions of the client"),
/// conformance/catalog/installvariant.json ("Legacy client variants"),
/// conformance/catalog/loaderlist.json and conformance/catalog/clientgame.json ("Compatibility
/// of the client"), and the launcher part of conformance/catalog/offered.json ("Offered
/// variants").
public class ClientConformanceTests {
  private static TheoryData<string, int> Cases(string[] path, string member) {
    TheoryData<string, int> data = [];
    using JsonDocument fixture = Conformance.Json(path);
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
    using JsonDocument fixture = Conformance.Json(path);
    return fixture.RootElement.GetProperty(member)[index].Clone();
  }

  public static TheoryData<string, int> ClientVersionFiles() =>
      Cases(["mc", "clientversions.json"], "files");

  public static TheoryData<string, int> ClientVersionCases() =>
      Cases(["mc", "clientversions.json"], "cases");

  public static TheoryData<string, int> InstallVariantCases() =>
      Cases(["catalog", "installvariant.json"], "cases");

  public static TheoryData<string, int> LoaderLookups() =>
      Cases(["catalog", "loaderlist.json"], "lookups");

  public static TheoryData<string, int> ClientGameCases() =>
      Cases(["catalog", "clientgame.json"], "cases");

  public static TheoryData<string, int> OfferedCases() => Cases(["catalog", "offered.json"], "mods");

  private static void AssertVersions(
      string description, JsonElement expected, IReadOnlyList<GameVersionEntry> actual) {
    GameVersionEntry[] want = [
      .. expected.EnumerateArray().Select(v => new GameVersionEntry(
          v.GetProperty("version").GetString()!, v.GetProperty("preview").GetBoolean())),
    ];
    Assert.True(
        want.SequenceEqual(actual),
        $"{description}: read {string.Join(", ", actual.Select(v => $"{v.Version}{(v.Preview ? "*" : "")}"))}");
  }

  [Theory]
  [MemberData(nameof(ClientVersionFiles))]
  public void Parse_RealFile_GivesTheVersionsTheFixtureSays(string file, int index) {
    JsonElement item = Case(["mc", "clientversions.json"], "files", index);
    string json = File.ReadAllText(Conformance.PathOf([.. file.Split('/')]));

    IReadOnlyList<GameVersionEntry> versions = GameVersionLists.Parse(
        "client", item.GetProperty("platform").GetString()!, json);

    AssertVersions(file, item.GetProperty("versions"), versions);
  }

  [Theory]
  [MemberData(nameof(ClientVersionCases))]
  public void Parse_Document_GivesTheVersionsTheFixtureSays(string description, int index) {
    JsonElement item = Case(["mc", "clientversions.json"], "cases", index);

    IReadOnlyList<GameVersionEntry> versions = GameVersionLists.Parse(
        "client", item.GetProperty("platform").GetString()!,
        item.GetProperty("document").GetRawText());

    AssertVersions(description, item.GetProperty("versions"), versions);
  }

  [Theory]
  [MemberData(nameof(InstallVariantCases))]
  public async Task InstallVariant_AsksForTheVariantTheFixtureSays(string description, int index) {
    JsonElement item = Case(["catalog", "installvariant.json"], "cases", index);
    CatalogDetail detail =
        await CatalogConformanceTests.ReadFile(item.GetProperty("file").GetString()!);

    VariantRequest request = LegacyVariants.InstallVariant(
        detail, item.GetProperty("version").GetString()!, item.GetProperty("variant").GetString()!);

    Assert.True(
        new VariantRequest(
            item.GetProperty("request").GetString()!, item.GetProperty("fallback").GetBoolean())
        == request,
        $"{description}: asks for {request}");
  }

  [Fact]
  public async Task LoaderDbOf_File_HasTheGamesTheFixtureSays() {
    using JsonDocument fixture = Conformance.Json("catalog", "loaderlist.json");
    CatalogDetail detail = await CatalogConformanceTests.ReadFile(
        fixture.RootElement.GetProperty("file").GetString()!);

    LoaderDb db = LoaderDb.Of(detail);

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
  public async Task LoaderDbVersions_Game_AreWhatTheFixtureSays(string description, int index) {
    JsonElement item = Case(["catalog", "loaderlist.json"], "lookups", index);
    using JsonDocument fixture = Conformance.Json("catalog", "loaderlist.json");
    CatalogDetail detail = await CatalogConformanceTests.ReadFile(
        fixture.RootElement.GetProperty("file").GetString()!);

    IReadOnlyList<string> versions =
        LoaderDb.Of(detail).Versions(item.GetProperty("game").GetString()!);

    Assert.True(
        item.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!)
            .SequenceEqual(versions),
        $"{description}: {string.Join(", ", versions)}");
  }

  [Theory]
  [MemberData(nameof(ClientGameCases))]
  public void Satisfies_GameAndRange_IsWhatTheFixtureSays(string description, int index) {
    JsonElement item = Case(["catalog", "clientgame.json"], "cases", index);

    bool satisfies = GameVersions.Satisfies(
        item.GetProperty("game").GetString()!, item.GetProperty("range").GetString()!);

    Assert.True(item.GetProperty("satisfies").GetBoolean() == satisfies, description);
  }

  [Theory]
  [MemberData(nameof(OfferedCases))]
  public async Task OfferedVariants_Launcher_AreWhatTheFixtureSays(string description, int index) {
    JsonElement item = Case(["catalog", "offered.json"], "mods", index);
    CatalogDetail detail = await CatalogConformanceTests.ReadFile(item.GetProperty("file").GetString()!);

    JsonElement[] versions = [.. item.GetProperty("versions").EnumerateArray()];
    Assert.Equal(versions.Length, detail.Versions.Count);
    for (int i = 0; i < versions.Length; i++) {
      foreach (JsonProperty platform in versions[i].GetProperty("launcher").EnumerateObject()) {
        IReadOnlyList<string> offered = detail.Versions[i].OfferedVariants("client", platform.Name);
        Assert.True(
            platform.Value.EnumerateArray().Select(v => v.GetString()!).SequenceEqual(offered),
            $"{description}: {detail.Versions[i].Version} on {platform.Name} offers"
            + $" {string.Join(", ", offered.Select(v => $"'{v}'"))}");
      }
    }
  }
}
