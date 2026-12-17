using System.Text.Json;
using Lip.Sdk.Catalog;
using CatalogIndex = Lip.Sdk.Catalog.InternalCatalogIndex;

namespace Lip.Sdk.Tests.Catalog;

/// The catalogue (prot/lip-catalog.7.scd), verified against conformance/catalog/offered.json
/// ("Offered variants", for lip), conformance/catalog/compat.json ("Compatibility of the
/// server") and conformance/catalog/heat-edge.json ("Members" and "Popularity").
public class CatalogConformanceTests {
  public static TheoryData<string, int> OfferedCases() => Cases("offered.json", "mods");

  public static TheoryData<string, int> CompatCases() => Cases("compat.json", "server");

  public static TheoryData<string, int> HeatEdgeCases() => Cases("heat-edge.json", "cases");

  private static TheoryData<string, int> Cases(string file, string member) {
    TheoryData<string, int> data = [];
    using JsonDocument fixture = Conformance.Json("catalog", file);
    int index = 0;
    foreach (JsonElement item in fixture.RootElement.GetProperty(member).EnumerateArray()) {
      data.Add(item.GetProperty("description").GetString()!, index++);
    }

    return data;
  }

  private static JsonElement Case(string file, string member, int index) {
    using JsonDocument fixture = Conformance.Json("catalog", file);
    return fixture.RootElement.GetProperty(member)[index].Clone();
  }

  /// The version as GetDetailAsync reads it from the file of a mod that lists it alone.
  private static async Task<CatalogVersion> Read(JsonElement version) {
    string json = $$"""{"id": "github.com/a/b", "versions": [{{version.GetRawText()}}]}""";
    ModCatalogClient client = new((_, _) => Task.FromResult(json));
    CatalogDetail detail =
        await client.GetDetailAsync("github.com/a/b", TestContext.Current.CancellationToken);
    return Assert.Single(detail.Versions);
  }

  /// A file of the catalogue below conformance/catalog/, by its path there, as GetDetailAsync reads
  /// it.
  internal static Task<CatalogDetail> ReadFile(string file) {
    string json = File.ReadAllText(Conformance.PathOf(["catalog", .. file.Split('/')]));
    ModCatalogClient client = new((_, _) => Task.FromResult(json));
    return client.GetDetailAsync("github.com/a/b", TestContext.Current.CancellationToken);
  }

  /// The versions of a real file of the catalogue, each with the variants that it offers to
  /// lip, and the latest version with the variant that lip offers first ("Offered variants").
  [Theory]
  [MemberData(nameof(OfferedCases))]
  public async Task GetDetail_File_OffersTheVariantsTheFixtureSays(string description, int index) {
    JsonElement item = Case("offered.json", "mods", index);

    CatalogDetail detail = await ReadFile(item.GetProperty("file").GetString()!);

    JsonElement[] versions = [.. item.GetProperty("versions").EnumerateArray()];
    Assert.True(
        versions.Select(v => v.GetProperty("version").GetString()!)
            .SequenceEqual(detail.Versions.Select(v => v.Version), StringComparer.Ordinal),
        $"{description}: the versions are {string.Join(", ", detail.Versions.Select(v => v.Version))}");
    for (int i = 0; i < versions.Length; i++) {
      string[] expected = [
        .. versions[i].GetProperty("lip").EnumerateArray().Select(v => v.GetString()!),
      ];
      IReadOnlyList<string> offered = detail.Versions[i].Variants;
      Assert.True(
          expected.SequenceEqual(offered, StringComparer.Ordinal),
          $"{description}: {detail.Versions[i].Version} offers"
          + $" {string.Join(", ", offered.Select(v => $"'{v}'"))}");
    }

    Assert.True(
        item.GetProperty("latestVersion").GetString() == detail.LatestVersion,
        $"{description}: the latest version is {detail.LatestVersion}");
    Assert.True(
        Conformance.StringOrNull(item, "lipFirst") == detail.LatestVariant,
        $"{description}: lip offers '{detail.LatestVariant}' first");
  }

  /// The mods of index.json that reading leaves in, in its order, each with its k, its
  /// percentile and its heat among them.
  [Theory]
  [MemberData(nameof(HeatEdgeCases))]
  public async Task GetIndex_Mods_RankAsTheFixtureSays(string description, int index) {
    JsonElement item = Case("heat-edge.json", "cases", index);
    string json = $$"""{"mods": {{item.GetProperty("mods").GetRawText()}}}""";
    ModCatalogClient client = new((_, _) => Task.FromResult(json));

    CatalogIndex catalog = await client.GetIndexAsync(TestContext.Current.CancellationToken);

    JsonElement[] ranks = [.. item.GetProperty("ranks").EnumerateArray()];
    Assert.True(
        ranks.Select(rank => rank.GetProperty("id").GetString()!)
            .SequenceEqual(catalog.Mods.Select(mod => mod.Id), StringComparer.Ordinal),
        $"{description}: the mods are {string.Join(", ", catalog.Mods.Select(m => $"'{m.Id}'"))}");
    for (int i = 0; i < ranks.Length; i++) {
      CatalogMod mod = catalog.Mods[i];
      string what = $"{description}: mod '{mod.Id}'";
      Assert.True(
          (double)ranks[i].GetProperty("k").GetInt32() / ranks.Length == mod.Percentile,
          $"{what}: k");
      Assert.True(ranks[i].GetProperty("percentile").GetDouble() == mod.Percentile, $"{what}: percentile");
      Assert.True(ranks[i].GetProperty("heat").GetInt64() == mod.Heat, $"{what}: heat {mod.Heat}");
    }
  }

  [Theory]
  [MemberData(nameof(CompatCases))]
  public async Task IsCompatible_Version_FitsAsTheFixtureSays(string description, int index) {
    JsonElement item = Case("compat.json", "server", index);
    CatalogVersion version = await Read(item.GetProperty("version"));
    CatalogWorkspace workspace = new(
        Conformance.StringOrNull(item, "game"), Conformance.StringOrNull(item, "loader"));

    bool fits = CatalogCompatibility.IsCompatible(
        version, item.GetProperty("variant").GetString()!, workspace);

    Assert.True(item.GetProperty("fits").GetBoolean() == fits, description);
  }
}
