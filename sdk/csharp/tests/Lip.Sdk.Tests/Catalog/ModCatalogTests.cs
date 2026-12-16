using System.Text.Json;
using Lip.Sdk.Catalog;
using Lip.Sdk.Mcmod;
using Semver;

namespace Lip.Sdk.Tests.Catalog;

/// The catalogue (prot/lip-tui.1.scd, "Catalogue").
public class ModCatalogTests {
  private const string Index = """
      {
        "url": "https://levimc.org/mods/",
        "stats": {"projects": 4},
        "mods": [
          {
            "id": "github.com/LiteLDev/LegacyMoney", "name": "LegacyMoney", "owner": "LiteLDev",
            "description": "LLMoney, but adapted to LeviLamina",
            "tags": ["type:mod", "platform:levilamina", "library", "economy"],
            "side": ["server", "client"], "platform": ["win-x64"],
            "games": {"server": ["1.26.60", "1.26.51"], "client": ["1.21.0"]},
            "kinds": ["modpack"],
            "deps": {"@modpack": "*", "github.com/LiteLDev/LeviLamina": "26.60.*"},
            "stars": 12, "downloads": 55912,
            "updated": "2026-11-03T13:14:02Z", "created": "2023-12-29T13:10:56Z",
            "license": "MIT",
            "url": "https://levimc.org/mods/github.com/LiteLDev/LegacyMoney/", "requiredBy": 3
          },
          {
            "id": "github.com/IceBlcokMC/PLand", "name": "PLand", "owner": "IceBlcokMC",
            "description": "基于 LeviLamina 的领地系统", "tags": ["land", "pland", "Server"],
            "side": ["server"], "platform": ["win-x64"], "stars": 35, "license": "LGPL-3.0",
            "kinds": ["addon", "mod", "skin"],
            "deps": {
              "github.com/LiteLDev/LeviLamina": "26.60.*",
              "github.com/LiteLDev/LegacyMoney#lib": "0.23.*"
            },
            "updated": "2026-11-04T00:00:00Z", "created": "2024-06-01T00:00:00Z"
          },
          {
            "id": "github.com/LiteLDev/Arke", "name": "Arke", "owner": "LiteLDev",
            "description": "Shader packs", "tags": ["shader"], "side": ["client"],
            "platform": ["win-x64"], "stars": 63, "downloads": 0, "kinds": ["modpack"],
            "updated": "2026-11-08T03:02:57Z", "created": "2026-11-07T05:55:46Z"
          },
          {"id": "github.com/LiteLDev/Arke", "name": "Duplicate"},
          {"name": "No id"}
        ]
      }
      """;

  private static async Task<CatalogIndex> ReadIndex() =>
      await new ModCatalogClient((_, _) => Task.FromResult(Index)).GetIndexAsync(
          TestContext.Current.CancellationToken);

  [Theory]
  [InlineData(false, "github.com/LiteLDev/LegacyMoney")]
  [InlineData(false, "github.com/LiteLDev/LeviLamina#client")]
  [InlineData(true, "github.com/LiteLDev/LeviLamina")]
  [InlineData(true, "github.com/liteldev/levilamina")]
  [InlineData(true, "github.com/LiteLDev/bds")]
  [InlineData(true, "github.com/LiteLDev/bds#linux")]
  public void DeclaresGame_ByADependencyOnTheServerOrTheLoader(bool declares, string dependency) {
    // prot/lip-install.1.scd, "Setting up": a package that depends on the server source, or on
    // the loader source without a variant, sets up a workspace without a game.
    CatalogMod mod = new(
        "example.com/mod", "Mod", "", "", [], ["server"], ["win-x64"], [],
        new Dictionary<string, string> { [dependency] = "*" }, 0, null, null, 0, "");

    Assert.Equal(declares, mod.DeclaresGame);
    Assert.True((mod with { Kinds = ["modpack"] }).DeclaresGame);
  }

  [Fact]
  public async Task GetIndex_ReadsTheModsOfIndexJson_OnceEach() {
    List<string> urls = [];
    ModCatalogClient client = new((url, _) => {
      urls.Add(url);
      return Task.FromResult(Index);
    });

    CatalogIndex index = await client.GetIndexAsync(TestContext.Current.CancellationToken);

    Assert.Equal(["https://levimc.org/api/v5/mods/index.json"], urls);
    Assert.Equal(["LegacyMoney", "PLand", "Arke"], index.Mods.Select(mod => mod.Name));
    CatalogMod money = index.Mods[0];
    Assert.Equal("github.com/LiteLDev/LegacyMoney", money.Id);
    Assert.Equal(["server", "client"], money.Sides);
    Assert.Equal("26.60.*", money.Dependencies["github.com/LiteLDev/LeviLamina"]);
    // A virtual dependency names no package.
    Assert.DoesNotContain("@modpack", money.Dependencies.Keys);
    // A modpack by its "kinds".
    Assert.Equal([true, false, true], index.Mods.Select(mod => mod.Modpack));
    // Its kinds: the known ones of "kinds" in the categories' order.
    Assert.Equal(
        [["modpack"], ["mod", "addon"], ["modpack"]],
        index.Mods.Select(mod => mod.Kinds.ToArray()));
    // The games it is shown with and filtered by: those of the server.
    Assert.Equal(["1.26.60", "1.26.51"], money.GameVersions);
    Assert.Equal(["1.26.60", "1.26.51"], money.ServerGames);
    Assert.Empty(index.Mods[1].GameVersions);
    Assert.Null(index.Mods[1].ServerGames);
    Assert.Equal(12, money.Stars);
    // The downloads are a count, or unknown when the file leaves them out: not none.
    Assert.Equal(55912, money.Downloads);
    Assert.Null(index.Mods[1].Downloads);
    Assert.Equal(0, index.Mods[2].Downloads);
    Assert.Equal(3, money.RequiredBy);
    Assert.Equal(new DateTimeOffset(2026, 11, 3, 13, 14, 2, TimeSpan.Zero), money.Updated);
    Assert.True(money.RunsOn("server"));
    Assert.False(index.Mods[2].RunsOn("server"));
  }

  /// "kinds" alone tells a modpack, and "games" the versions of the game: "modpack",
  /// "@modpack" in "deps" and "gameVersions" are not read (prot/lip-catalog.7.scd, "Members").
  [Fact]
  public async Task GetIndex_ReadsNeitherModpackNorGameVersions() {
    ModCatalogClient client = new((_, _) => Task.FromResult("""
        {"mods": [
          {"id": "github.com/a/b", "modpack": true, "deps": {"@modpack": "*"},
           "gameVersions": ["1.26.60"], "kinds": ["skin"]},
          {"id": "github.com/a/c", "kinds": ["world", "modpack"]},
          {"id": "github.com/a/d", "kinds": ["library", "mod"]},
          {"id": "github.com/a/e", "kinds": ["library"]},
          {"id": "github.com/liteldev/LEVILAMINA", "kinds": ["mod"]}
        ]}
        """));

    CatalogIndex index = await client.GetIndexAsync(TestContext.Current.CancellationToken);

    Assert.Equal([false, true, false, false, false], index.Mods.Select(mod => mod.Modpack));
    // Without a known kind, a mod; a modpack is a modpack only; a library in the order of the
    // categories, a mod too without another kind; LeviLamina a library by the transitional
    // rule of "@library", its id compared as package ids are.
    Assert.Equal(
        [["mod"], ["modpack"], ["mod", "library"], ["mod", "library"], ["mod", "library"]],
        index.Mods.Select(mod => mod.Kinds.ToArray()));
    Assert.Empty(index.Mods[0].GameVersions);
    Assert.Null(index.Mods[0].ServerGames);
    Assert.False(index.Mods[0].DeclaresGame);
  }

  /// The stars and the downloads are non-negative integers, whether or not written with a
  /// fraction or an exponent; a value that is negative, has a fraction or is not a number is
  /// read as if it were missing (prot/lip-catalog.7.scd, "Members").
  [Theory]
  [InlineData("12", 12L)]
  [InlineData("0", 0L)]
  [InlineData("3.0", 3L)]
  [InlineData("1e2", 100L)]
  [InlineData("1.5E1", 15L)]
  [InlineData("-0", 0L)]
  [InlineData("9223372036854775807", long.MaxValue)]
  [InlineData("1e30", long.MaxValue)]
  [InlineData("2.5", null)]
  [InlineData("-1", null)]
  [InlineData("-3.0", null)]
  [InlineData("\"12\"", null)]
  [InlineData("null", null)]
  [InlineData("true", null)]
  public async Task GetIndex_StarsAndDownloads_AreNonNegativeIntegers(
      string value, long? expected) {
    string json = $$"""
        {"mods": [{"id": "github.com/a/b", "stars": {{value}}, "downloads": {{value}}}]}
        """;
    ModCatalogClient client = new((_, _) => Task.FromResult(json));

    CatalogMod mod = Assert.Single(
        (await client.GetIndexAsync(TestContext.Current.CancellationToken)).Mods);

    Assert.Equal(expected ?? 0, mod.Stars);
    Assert.Equal(expected, mod.Downloads);
  }

  [Fact]
  public async Task GetDetail_ReadsTheFileOfTheMod() {
    List<string> urls = [];
    ModCatalogClient client = new((url, _) => {
      urls.Add(url);
      return Task.FromResult("""
          {
            "id": "github.com/LiteLDev/LegacyMoney", "license": "MIT",
            "repository": "https://github.com/LiteLDev/LegacyMoney",
            "latest": {"variant": "", "version": "0.23.1"},
            "readmes": [
              {"file": "README.zh.md", "lang": "zh", "text": "中文"},
              {"file": "README.md", "lang": "en", "text": "English"}
            ],
            "versions": [
              {
                "version": "0.23.1", "prerelease": false, "released": "2026-11-03T13:14:02Z",
                "format": 4,
                "variants": {
                  "lua": [{
                    "side": "server", "platform": "win-x64",
                    "deps": {"github.com/LiteLDev/LeviLamina": "26.60.*"}
                  }],
                  "client": [{"side": "client", "platform": "win-x64"}],
                  "": [{"side": "client"}, {"side": "server"}]
                }
              },
              {"version": "0.23.0-rc.1", "prerelease": true}
            ]
          }
          """);
    });

    CatalogDetail detail = await client.GetDetailAsync(
        "github.com/LiteLDev/LegacyMoney", TestContext.Current.CancellationToken);

    Assert.Equal(
        ["https://levimc.org/api/v5/mods/github.com/LiteLDev/LegacyMoney/index.json"], urls);
    Assert.Equal("MIT", detail.License);
    Assert.Equal("0.23.1", detail.LatestVersion);
    // The README in the language of the interface; the one in Chinese for either script.
    Assert.Equal("English", detail.Readme("en"));
    Assert.Equal("中文", detail.Readme("zh-Hans"));
    Assert.Equal("中文", detail.Readme("zh-Hant"));
    Assert.Equal(["0.23.1", "0.23.0-rc.1"], detail.Versions.Select(v => v.Version));
    Assert.True(detail.Versions[1].Prerelease);
    // The variants with a build for a server, the default one first; the default one alone
    // for a version that does not say.
    Assert.Equal(["", "lua"], detail.Versions[0].Variants);
    Assert.Equal([""], detail.Versions[1].Variants);
    Assert.Equal(["", "lua"], detail.ServerVariants());
    // Every entry of every variant is kept, with what it is for and what it depends on.
    Assert.Equal(
        ["lua:server", "client:client", ":client", ":server"],
        detail.Versions[0].Builds.Select(build => $"{build.Variant}:{build.Side}"));
    CatalogBuild lua = Assert.Single(detail.Versions[0].ServerBuilds("lua"));
    Assert.Equal("win-x64", lua.Platform);
    Assert.Equal("26.60.*", lua.Dependencies["github.com/LiteLDev/LeviLamina"]);
    Assert.Empty(detail.Versions[0].ServerBuilds("").Single().Dependencies);
    Assert.Empty(detail.Versions[1].Builds);
  }

  // The catalogue folds the legacy client variants itself: the variants are read as the file
  // has them. A variant "client" or "client_<y>" of a version read from a tooth.json is for the
  // client only, and is not offered to lip even with an entry for a server; one of a version
  // of format 4 is a variant of its own (prot/lip-catalog.7.scd, "Offered variants").
  [Theory]
  [InlineData(null, new[] { "", "lua" }, "")]
  [InlineData(4, new[] { "", "client", "lua", "client_lua" }, "client")]
  public async Task GetDetail_ReadsTheVariantsAsTheFileHasThem(
      int? format, string[] offered, string first) {
    string formatMember = format is null ? "" : $"\"format\": {format},";
    ModCatalogClient client = new((_, _) => Task.FromResult($$$"""
        {"id": "github.com/a/b", "latest": {"variant": "client", "version": "1.0.0"},
         "versions": [{"version": "1.0.0", {{{formatMember}}}
          "variants": {
            "": [{"side": "server", "platform": "win-x64"}, {"side": "client", "platform": "win-x64", "deps": {"y": "1"}}],
            "client": [{"side": "server", "platform": "win-x64"}],
            "lua": [{"side": "server", "platform": "win-x64"}, {"side": "client", "platform": "win-x64"}],
            "client_lua": [{"side": "server", "platform": "win-x64"}]}}]}
        """));

    CatalogDetail detail = await client.GetDetailAsync("github.com/a/b", TestContext.Current.CancellationToken);

    CatalogVersion version = Assert.Single(detail.Versions);
    Assert.Equal(format, version.Format);
    Assert.Equal(
        [":server", ":client", "client:server", "lua:server", "lua:client", "client_lua:server"],
        version.Builds.Select(build => $"{build.Variant}:{build.Side}"));
    // The bare key "y" of deps names github.com/LiteLDev/y, as in a package file.
    Assert.Equal(["github.com/LiteLDev/y"], version.Builds[1].Dependencies.Keys);
    Assert.Equal(offered, version.Variants);
    Assert.Equal(first, detail.LatestVariant);
  }

  // A newest version with no entry for a server has no variant to offer (it used to fail).
  [Fact]
  public async Task GetDetail_NewestVersionWithoutServerEntry_HasNoLatestVariant() {
    ModCatalogClient client = new((_, _) => Task.FromResult("""
        {"id": "github.com/a/b", "latest": {"variant": "", "version": "1.0.0"},
         "versions": [{"version": "1.0.0", "format": 4,
                       "variants": {"": [{"side": "client", "platform": "win-x64"}]}}]}
        """));

    CatalogDetail detail = await client.GetDetailAsync("github.com/a/b", TestContext.Current.CancellationToken);

    Assert.Null(detail.LatestVariant);
    Assert.Empty(Assert.Single(detail.Versions).Variants);
  }

  // A version without variants offers "" alone; one whose variants have no entry, as an empty
  // object or as empty lists of entries, offers none (prot/lip-catalog.7.scd, "Offered
  // variants"), as the Go SDK reads it.
  [Theory]
  [InlineData("", new[] { "" })]
  [InlineData("""
      , "variants": null
      """, new[] { "" })]
  [InlineData("""
      , "variants": {}
      """, new string[0])]
  [InlineData("""
      , "variants": {"": [], "lua": []}
      """, new string[0])]
  public async Task GetDetail_OffersTheDefaultVariantOnlyForAVersionWithoutVariants(
      string variants, string[] offered) {
    ModCatalogClient client = new((_, _) => Task.FromResult($$"""
        {"id": "github.com/a/b", "latest": {"variant": "", "version": "1.0.0"},
         "versions": [{"version": "1.0.0", "format": 4 {{variants}} }]}
        """));

    CatalogDetail detail = await client.GetDetailAsync("github.com/a/b", TestContext.Current.CancellationToken);

    CatalogVersion version = Assert.Single(detail.Versions);
    Assert.Empty(version.Builds);
    Assert.Equal(offered.Length == 1, !version.ListsVariants);
    Assert.Equal(offered, version.Variants);
    Assert.Equal(offered.Length == 1 ? "" : null, detail.LatestVariant);
    Assert.Equal(
        offered.Length == 1,
        CatalogCompatibility.IsCompatible(version, "", new CatalogWorkspace("1.26.60", "26.60.7")));
  }

  [Theory]
  // A version with a "-" is a prerelease, whatever the file says; the latest is the newest
  // that is not one, or the newest when every one is.
  [InlineData("""[{"version": "1.0.0-rc.1"}, {"version": "0.9.0", "prerelease": true}]""", "0.9.0")]
  [InlineData("""[{"version": "1.0.0-rc.2"}, {"version": "1.0.0-rc.1"}]""", "1.0.0-rc.2")]
  public async Task GetDetail_TellsPrereleasesByTheirVersions_AndTheLatestIsNotOne(
      string versions, string latest) {
    ModCatalogClient client = new((_, _) => Task.FromResult(
        $$"""{"id": "github.com/a/b", "latest": {"version": "9.9.9"}, "versions": {{versions}}}"""));

    CatalogDetail detail = await client.GetDetailAsync(
        "github.com/a/b", TestContext.Current.CancellationToken);

    Assert.True(detail.Versions[0].Prerelease);
    Assert.Equal(detail.Versions[1].Version.Contains('-'), detail.Versions[1].Prerelease);
    Assert.Equal(latest, detail.LatestVersion);
  }

  [Theory]
  [InlineData("not json")]
  [InlineData("[]")]
  public async Task GetDetail_NotTheFileOfAMod_IsUnavailable(string content) {
    ModCatalogClient client = new((_, _) => Task.FromResult(content));

    await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
        client.GetDetailAsync("github.com/a/b", TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task GetIndex_RequestFails_IsUnavailable() {
    ModCatalogClient client = new((_, _) => throw new HttpRequestException("no network"));

    CatalogUnavailableException exception =
        await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
            client.GetIndexAsync(TestContext.Current.CancellationToken));

    Assert.Contains("no network", exception.Message);
  }

  [Fact]
  public async Task DisplayTags_HidesCommonTagsAndGroupsFeaturedOnes() {
    CatalogIndex index = await ReadIndex();

    Assert.Equal(["library", "economy"], CatalogQuery.DisplayTags(index.Mods[0]));
    // "land" counts as the featured tag "management"; "server" says what the side does.
    Assert.Equal(["management", "pland"], CatalogQuery.DisplayTags(index.Mods[1]));
    Assert.Equal("Management", CatalogQuery.Label("management"));
    Assert.Equal("pland", CatalogQuery.Label("pland"));
  }

  [Theory]
  // Every included tag, none of the excluded ones, one of the game versions.
  [InlineData("library,economy", "", "", "LegacyMoney")]
  [InlineData("library,management", "", "", "")]
  [InlineData("", "economy", "", "PLand,Arke")]
  [InlineData("", "economy,utility", "", "PLand")]
  [InlineData("library", "economy", "", "")]
  [InlineData("", "", "1.26.51", "LegacyMoney")]
  [InlineData("", "", "1.21.0,1.26.60", "LegacyMoney")]
  [InlineData("", "", "1.21.0", "")]
  [InlineData("", "pland", "1.26.60", "LegacyMoney")]
  public async Task Select_TagsAndGameVersions_Filter(
      string include, string exclude, string versions, string expected) {
    CatalogIndex index = await ReadIndex();
    static string[] Split(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries);

    IReadOnlyList<CatalogMod> mods = CatalogQuery.Select(
        index, "", new CatalogFilter(null, Split(include), Split(exclude), Split(versions)),
        CatalogSort.Relevance);

    Assert.Equal(expected, string.Join(',', mods.Select(mod => mod.Name)));
  }

  [Theory]
  // Under one of the license families.
  [InlineData("permissive", "", "", "LegacyMoney")]
  [InlineData("permissive,weak-copyleft", "", "", "LegacyMoney,PLand")]
  [InlineData("none", "", "", "Arke")]
  [InlineData("copyleft", "", "", "")]
  // Depending on every included package, in any case and variant, and on no excluded one.
  [InlineData("", "github.com/liteldev/levilamina", "", "LegacyMoney,PLand")]
  [InlineData("", "github.com/liteldev/levilamina,github.com/liteldev/legacymoney", "", "PLand")]
  [InlineData("", "", "github.com/liteldev/legacymoney", "LegacyMoney,Arke")]
  [InlineData("", "github.com/liteldev/levilamina", "github.com/liteldev/legacymoney", "LegacyMoney")]
  [InlineData("weak-copyleft", "github.com/liteldev/levilamina", "", "PLand")]
  public async Task Select_LicensesAndDependencies_Filter(
      string licenses, string include, string exclude, string expected) {
    CatalogIndex index = await ReadIndex();
    static string[] Split(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries);

    IReadOnlyList<CatalogMod> mods = CatalogQuery.Select(
        index, "",
        new CatalogFilter(null, [], [], []) {
          Licenses = Split(licenses),
          IncludeDependencies = Split(include),
          ExcludeDependencies = Split(exclude),
        },
        CatalogSort.Relevance);

    Assert.Equal(expected, string.Join(',', mods.Select(mod => mod.Name)));
  }

  [Theory]
  // Of one of the categories; of any when none is chosen.
  [InlineData("", "LegacyMoney,PLand,Arke")]
  [InlineData("mod", "PLand")]
  [InlineData("modpack", "LegacyMoney,Arke")]
  [InlineData("mod,modpack", "LegacyMoney,PLand,Arke")]
  [InlineData("addon", "PLand")]
  [InlineData("world", "")]
  [InlineData("addon,modpack", "LegacyMoney,PLand,Arke")]
  public async Task Select_Categories_Filter(string categories, string expected) {
    CatalogIndex index = await ReadIndex();

    IReadOnlyList<CatalogMod> mods = CatalogQuery.Select(
        index, "",
        new CatalogFilter(null, [], [], []) {
          Categories = categories.Split(',', StringSplitOptions.RemoveEmptyEntries),
        },
        CatalogSort.Relevance);

    Assert.Equal(expected, string.Join(',', mods.Select(mod => mod.Name)));
    Assert.Equal(
        ["mod", "modpack", "addon", "world", "library"],
        CatalogQuery.Categories.Select(category => category.Id));
  }

  [Theory]
  [InlineData("github.com/a/b", "MIT", "MIT", "permissive")]
  [InlineData("github.com/a/b", "BSD-3-Clause", "BSD-3-Clause", "permissive")]
  [InlineData("github.com/a/b", "LGPL-3.0", "LGPL-3.0", "weak-copyleft")]
  [InlineData("github.com/a/b", "gpl-3.0", "gpl-3.0", "copyleft")]
  [InlineData("github.com/a/b", "AGPL-3.0", "AGPL-3.0", "copyleft")]
  [InlineData("github.com/a/b", "NOASSERTION", "NOASSERTION", "other")]
  [InlineData("github.com/a/b", null, null, "none")]
  [InlineData("github.com/a/b", "", null, "none")]
  // A license that GitHub cannot tell and levimc.org/mods overrides.
  [InlineData("github.com/Ieckseyr/HologramLib", "NOASSERTION", "MIT", "permissive")]
  public void LicenseFamily_SortsTheLicenseOfAModIntoAFamily(
      string id, string? license, string? shown, string family) {
    CatalogMod mod = new(id, "x", "", "", [], [], [], [], new Dictionary<string, string>(), 0,
        null, null, 0, "", license);

    Assert.Equal(shown, CatalogQuery.LicenseOf(mod));
    Assert.Equal(family, CatalogQuery.LicenseFamily(mod));
  }

  [Fact]
  public void IsFeatured_TellsTheFeaturedTagsFromTheOthers() {
    Assert.True(CatalogQuery.IsFeatured("management"));
    Assert.False(CatalogQuery.IsFeatured("pland"));
  }

  [Theory]
  // Without a search, the order of index.json.
  [InlineData("", "server", null, CatalogSort.Relevance, "LegacyMoney,PLand")]
  [InlineData("", "client", null, CatalogSort.Relevance, "LegacyMoney,Arke")]
  // PLand and Arke have one mod above them, LegacyMoney two; Arke was updated last.
  [InlineData("", null, null, CatalogSort.Popularity, "Arke,PLand,LegacyMoney")]
  [InlineData("", null, null, CatalogSort.Updated, "Arke,PLand,LegacyMoney")]
  [InlineData("", null, null, CatalogSort.Newest, "Arke,PLand,LegacyMoney")]
  [InlineData("", null, "management", CatalogSort.Relevance, "PLand")]
  [InlineData("领地", null, null, CatalogSort.Relevance, "PLand")]
  // Equal matches in the order of index.json.
  [InlineData("liteldev", null, null, CatalogSort.Relevance, "LegacyMoney,Arke")]
  [InlineData("liteldev shader", null, null, CatalogSort.Relevance, "Arke")]
  [InlineData("economy", null, null, CatalogSort.Relevance, "LegacyMoney")]
  // The name weighs most, then the repository and the tags, then the description.
  [InlineData("l", null, null, CatalogSort.Relevance, "LegacyMoney,PLand,Arke")]
  [InlineData("nothing-matches", null, null, CatalogSort.Relevance, "")]
  public async Task Select_FiltersSearchesAndOrders(
      string search, string? side, string? tag, CatalogSort sort, string expected) {
    CatalogIndex index = await ReadIndex();

    IReadOnlyList<CatalogMod> mods = CatalogQuery.Select(
        index, search, new CatalogFilter(side, tag is null ? [] : [tag], [], []), sort);

    Assert.Equal(expected, string.Join(',', mods.Select(mod => mod.Name)));
  }

  /// A mod with what the orders and the popularity look at.
  private static CatalogMod Mod(
      string id, int stars, long? downloads = null, int updated = 0, int created = 0) =>
      new(id, id, "", "", [], ["server"], [], [], new Dictionary<string, string>(), stars,
          updated == 0 ? null : new DateTimeOffset(2026, 1, updated, 0, 0, 0, TimeSpan.Zero),
          created == 0 ? null : new DateTimeOffset(2025, 1, created, 0, 0, 0, TimeSpan.Zero),
          0, "") {
        Downloads = downloads,
      };

  /// The heat fixture that every client of the catalogue shares (conformance/catalog/heat.json):
  /// mods by their stars and downloads, with the k, the percentile and the heat each must have.
  [Fact]
  public void Ranks_AreThoseOfTheSharedFixture() {
    using JsonDocument fixture = JsonDocument.Parse(
        File.ReadAllText(Path.Join(AppContext.BaseDirectory, "conformance", "catalog", "heat.json")));
    JsonElement[] mods = [.. fixture.RootElement.GetProperty("mods").EnumerateArray()];

    IReadOnlyList<CatalogPopularity.Rank> ranks = CatalogPopularity.Ranks([
      .. mods.Select(mod => (
          mod.GetProperty("stars").GetInt64(),
          mod.TryGetProperty("downloads", out JsonElement d) ? d.GetInt64() : (long?)null)),
    ]);

    Assert.Equal(8, ranks.Count);
    for (int i = 0; i < mods.Length; i++) {
      string id = mods[i].GetProperty("id").GetString()!;
      Assert.True(
          mods[i].GetProperty("k").GetInt32() == ranks[i].Above, $"k of {id}");
      Assert.True(
          mods[i].GetProperty("percentile").GetDouble() == ranks[i].Percentile,
          $"percentile of {id}");
      Assert.True(mods[i].GetProperty("heat").GetInt64() == ranks[i].Heat, $"heat of {id}");
    }

    Assert.Empty(CatalogPopularity.Ranks([]));
  }

  [Fact]
  public async Task GetIndex_GivesEveryModItsPercentileAndItsHeat_AmongTheWholeIndex() {
    CatalogIndex index = await ReadIndex();

    // LegacyMoney has two mods above it by stars; PLand one by stars and, without a count,
    // one by downloads; Arke none by stars and one by downloads.
    Assert.Equal([2 / 3.0, 1 / 3.0, 1 / 3.0], index.Mods.Select(mod => mod.Percentile));
    // S = 63, 35, 12 and D = 55912, 0, 0: sqrt(13 * 1) and sqrt(36 * 1), less one.
    Assert.Equal([3, 5, 5], index.Mods.Select(mod => mod.Heat));

    // A search or a filter does not rank the mods again.
    CatalogMod pland = Assert.Single(
        CatalogQuery.Select(index, "pland", CatalogFilter.For(null), CatalogSort.Relevance));
    Assert.Equal(5, pland.Heat);
  }

  [Theory]
  // Least above first, then the last updated, then the id.
  [InlineData(CatalogSort.Popularity, "b,D,c,a,e")]
  // The last updated, then least above, then the id, whatever its case.
  [InlineData(CatalogSort.Updated, "e,b,D,a,c")]
  // The last created, then least above, then the id.
  [InlineData(CatalogSort.Newest, "c,b,a,D,e")]
  // Without a search, the order of index.json.
  [InlineData(CatalogSort.Relevance, "e,D,c,b,a")]
  public void Select_Orders(CatalogSort sort, string expected) {
    CatalogIndex index = new(CatalogPopularity.Ranked([
      Mod("e", stars: 1, downloads: 1, updated: 9, created: 1),
      Mod("D", stars: 5, downloads: 50, updated: 3, created: 2),
      Mod("c", stars: 5, downloads: 50, updated: 2, created: 9),
      Mod("b", stars: 9, downloads: 90, updated: 3, created: 5),
      Mod("a", stars: 5, downloads: 10, updated: 3, created: 5),
    ]));

    IReadOnlyList<CatalogMod> mods = CatalogQuery.Select(
        index, "", new CatalogFilter(null, [], [], []), sort);

    Assert.Equal(expected, string.Join(',', mods.Select(mod => mod.Id)));
  }

  [Fact]
  public void Select_ProjectsOfCurseForge_KeepTheOrderOfCurseForge_AndAreFiltered() {
    CatalogMod Project(string id, string game) =>
        Mod(id, 0, 10) with { GameVersions = [game], Source = CatalogSource.CurseForge };
    CurseForgeListing listing = new(
        [Project("curseforge.com/3", "1.21.0"), Project("curseforge.com/1", "1.26.60"),
          Project("curseforge.com/2", "1.21.0")],
        Exhausted: true);

    Assert.Equal(
        ["curseforge.com/3", "curseforge.com/2"],
        CatalogQuery.Select(listing, new CatalogFilter(null, [], [], ["1.21.0"]))
            .Select(mod => mod.Id));
  }

  [Fact]
  public void CatalogSort_NamesTheOrdersOfLevimcOrg_InItsOrder() =>
      Assert.Equal(
          [CatalogSort.Relevance, CatalogSort.Popularity, CatalogSort.Updated, CatalogSort.Newest],
          Enum.GetValues<CatalogSort>());

  [Theory]
  [InlineData("github.com/LiteLDev/LegacyMoney", "LegacyMoney")]
  [InlineData("GitHub.com/liteldev/legacymoney", "LegacyMoney")]
  [InlineData("github.com/LiteLDev/LegacyMoney#lua", "LegacyMoney")]
  [InlineData("github.com/LiteLDev/LegacyMoney2", null)]
  [InlineData("github.com/LiteLDev", null)]
  public async Task Find_GivesTheModOfAnInstalledPackage(string identity, string? expected) {
    CatalogIndex index = await ReadIndex();

    Assert.Equal(expected, index.Find(identity)?.Name);
  }

  [Fact]
  public void CatalogWorkspace_ReadsTheGameAndTheLoaderOfTheInstalledPackages() {
    CatalogWorkspace workspace = CatalogWorkspace.Of([
      new InstalledPackage("github.com/acme/Alpha", "1.2.0", true),
      new InstalledPackage("github.com/LiteLDev/bds#linux", "1.26.60", true),
      new InstalledPackage("github.com/liteldev/levilamina", "26.60.7", true),
    ]);

    Assert.Equal(new CatalogWorkspace("1.26.60", "26.60.7"), workspace);
    Assert.Equal(new CatalogWorkspace(null, null), CatalogWorkspace.Of([]));
  }

  private const string Loader = "github.com/LiteLDev/LeviLamina";
  private const string Game = "github.com/LiteLDev/bds";

  /// A version with one entry per variant given as "variant|side|id range,id range".
  private static CatalogVersion Version(string name, params string[] builds) =>
      new(name, name.Contains('-'), null, [
        .. builds.Select(build => {
          string[] parts = build.Split('|', 3);
          return new CatalogBuild(
              parts[0], parts[1], "win-x64",
              parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries)
                  .Select(dependency => dependency.Split(' ', 2))
                  .ToDictionary(pair => pair[0], pair => pair[1]));
        }),
      ]);

  [Theory]
  // The range of LeviLamina contains the installed one, or not.
  [InlineData("", "1.26.60", "26.60.7", true)]
  [InlineData("", "1.26.60", "26.50.2", false)]
  // A mod that needs LeviLamina does not fit a workspace without it.
  [InlineData("", "1.26.60", null, false)]
  // A variant that depends on neither fits any workspace.
  [InlineData("plain", "1.26.60", null, true)]
  [InlineData("plain", null, null, true)]
  // A dependency on the game is compared with the game.
  [InlineData("game", "1.26.60", null, true)]
  [InlineData("game", "1.21.0", null, false)]
  [InlineData("game", null, null, false)]
  // One entry that fits is enough.
  [InlineData("two", "1.26.60", "26.50.2", true)]
  // A range that cannot be read rules nothing out.
  [InlineData("odd", "1.26.60", "26.50.2", true)]
  // An entry for another platform than that of lip does not count; one without does.
  [InlineData("linux", "1.26.60", "26.60.7", false)]
  [InlineData("any", "1.26.60", "26.60.7", true)]
  // Only variants with an entry for a server count.
  [InlineData("client", "1.26.60", "26.60.7", false)]
  [InlineData("none", "1.26.60", "26.60.7", false)]
  public void IsCompatible_ComparesTheRangesOfAVariantWithTheWorkspace(
      string variant, string? game, string? loader, bool expected) {
    CatalogVersion version = Version(
        "1.0.0",
        $"|server|{Loader} 26.60.*,github.com/acme/Other 9.*",
        "plain|server|github.com/acme/Other 9.*",
        $"game|server|{Game}#linux 1.26.60",
        $"two|server|{Loader} 26.60.*",
        $"two|server|{Loader} 26.50.*",
        $"odd|server|{Loader} not-a-range",
        $"client|client|{Loader} 26.60.*");
    version = version with {
      Builds = [
        .. version.Builds,
        new CatalogBuild("linux", "server", "linux-x64", new Dictionary<string, string>()),
        new CatalogBuild("any", "server", "", new Dictionary<string, string>()),
      ],
    };

    Assert.Equal(
        expected,
        CatalogCompatibility.IsCompatible(version, variant, new CatalogWorkspace(game, loader)));
  }

  /// The games that the catalogue derived along every dependency rule on the game, a.b.c or
  /// a.b.c-patch.d; the dependencies on LeviLamina still count (prot/lip-tui.1.scd,
  /// "Catalogue").
  [Theory]
  [InlineData("1.26.60", "26.60.7", true)]
  [InlineData("1.26.60-patch.5", "26.60.7", true)]
  [InlineData("1.26.50", "26.60.7", false)]
  [InlineData(null, "26.60.7", false)]
  [InlineData("1.26.60", "26.50.2", false)]
  public void IsCompatible_WithGames_ComparesThemWithTheGame(
      string? game, string? loader, bool expected) {
    // The version depends on a script engine only, and on LeviLamina, with no range of the
    // game of its own; the catalogue says which games it reaches.
    CatalogVersion version = Version(
        "1.0.0", $"|server|github.com/acme/Engine 1.*,{Loader} 26.60.*") with {
      ServerGames = ["1.26.60", "1.26.40"],
    };

    Assert.Equal(
        expected,
        CatalogCompatibility.IsCompatible(version, "", new CatalogWorkspace(game, loader)));
  }

  [Fact]
  public void IsCompatible_WithGames_RulesOverTheOwnRangeOfTheGame() {
    CatalogVersion version = Version("1.0.0", $"|server|{Game} 1.21.*") with {
      ServerGames = ["1.26.60"],
    };

    Assert.True(CatalogCompatibility.IsCompatible(version, "", new("1.26.60", null)));
    Assert.False(CatalogCompatibility.IsCompatible(version, "", new("1.21.0", null)));
  }

  [Fact]
  public async Task GetDetail_ReadsTheGamesOfTheServerOfEachVersion() {
    ModCatalogClient client = new((_, _) => Task.FromResult("""
        {"id": "github.com/a/b", "versions": [
          {"version": "1.1.0", "format": 4, "games": {"server": ["1.26.60"], "client": ["1.26.60"]},
           "variants": {"": [{"side": "server", "platform": "win-x64"}]}},
          {"version": "1.0.0", "format": 4, "games": {"client": ["1.26.50"]},
           "variants": {"": [{"side": "server", "platform": "win-x64"}]}}]}
        """));

    CatalogDetail detail =
        await client.GetDetailAsync("github.com/a/b", TestContext.Current.CancellationToken);

    Assert.Equal(["1.26.60"], detail.Versions[0].ServerGames);
    Assert.Null(detail.Versions[1].ServerGames);
  }

  [Fact]
  public void Versions_AreThoseOfTheVariantThatFit_InTheOrderOfTheFile() {
    CatalogDetail detail = new("github.com/acme/Alpha", null, null, "1.3.0", "", [
      Version("1.3.0", $"|server|{Loader} 26.70.*", $"lua|server|{Loader} 26.60.*"),
      Version("1.2.0", $"|server|{Loader} 26.60.*"),
      Version("1.2.0-rc.1", $"|server|{Loader} 26.60.*"),
      Version("1.1.0", $"|server|{Loader} 26.50.*"),
      // A version whose variants the file does not list is of the default variant, and fits.
      Version("1.0.0"),
    ], []);
    CatalogWorkspace workspace = new("1.26.60", "26.60.7");

    Assert.Equal(
        ["1.2.0", "1.2.0-rc.1", "1.0.0"],
        CatalogCompatibility.Versions(detail, "", workspace).Select(version => version.Version));
    Assert.Equal(
        ["1.3.0"],
        CatalogCompatibility.Versions(detail, "lua", workspace).Select(version => version.Version));
    Assert.Empty(
        CatalogCompatibility.Versions(detail, "lua", new CatalogWorkspace("1.26.60", null)));
    Assert.True(CatalogCompatibility.NeedsLoader(detail, "lua"));
    Assert.False(CatalogCompatibility.NeedsLoader(detail, "other"));
  }

  [Fact]
  public void Readme_IsTheOneInTheInterfaceLanguage() {
    CatalogDetail Detail(params (string? Lang, string Text)[] readmes) =>
        new("github.com/acme/alpha", null, null, null, null, [],
            [.. readmes.Select(readme => new CatalogReadme(readme.Lang, readme.Text))]);

    CatalogDetail all = Detail(("en", "en"), ("zh-Hans", "hans"), ("zh-Hant", "hant"));
    Assert.Equal("en", all.Readme("en"));
    Assert.Equal("hans", all.Readme("zh-Hans"));
    Assert.Equal("hant", all.Readme("zh-Hant"));

    // Chinese in the other script before English.
    CatalogDetail hans = Detail(("en", "en"), ("zh-Hans", "hans"));
    Assert.Equal("hans", hans.Readme("zh-Hant"));
    CatalogDetail hant = Detail(("en", "en"), ("zh-Hant", "hant"));
    Assert.Equal("hant", hant.Readme("zh-Hans"));

    // Otherwise the first, README.md: in English, in another language, or in none known.
    CatalogDetail chineseOnly = Detail(("zh-Hans", "hans"));
    Assert.Equal("hans", chineseOnly.Readme("en"));
    CatalogDetail unknown = Detail((null, "first"), ("ja", "ja"));
    Assert.Equal("first", unknown.Readme("zh-Hans"));
    Assert.Equal("first", unknown.Readme("en"));

    Assert.Null(Detail().Readme("en"));
  }

  [Fact]
  public void LoaderSupport_TellsWhichGamesHaveALeviLamina() {
    LoaderSupport support = new(new CatalogDetail(Loader, null, null, "26.70.0-rc.1", "", [
      // A prerelease counts only for a game that no other version is for.
      Version("26.70.0-rc.2", $"|server|{Game} 1.26.70"),
      Version("26.70.0-rc.1", $"|server|{Game} 1.26.70"),
      Version("26.60.8-rc.1", $"|server|{Game} 1.26.60"),
      Version("26.60.7", $"|server|{Game} 1.26.60", "client|client|"),
      Version("26.60.6", $"|server|{Game} 1.26.60"),
      Version("26.50.2", $"|server|{Game} 1.26.50 || 1.26.51"),
      // Not the game of lip, an entry for a client, and no entry at all: none counts.
      Version("0.4.2", "|server|github.com/tooth-hub/bds 1.20.50"),
      Version("0.4.1", $"client|client|{Game} 1.20.40"),
      Version("0.4.0"),
    ], []));

    Assert.Equal("26.60.7", support.VersionFor("1.26.60"));
    Assert.Equal("26.50.2", support.VersionFor("1.26.51"));
    Assert.Equal("26.70.0-rc.2", support.VersionFor(SemVersion.Parse("1.26.70")));
    Assert.Null(support.VersionFor("1.20.50"));
    Assert.Null(support.VersionFor("1.20.40"));
    Assert.Null(support.VersionFor("not a version"));
    Assert.True(support.Supports("1.26.50"));
    Assert.False(support.Supports(SemVersion.Parse("1.21.0")));
  }

  [Fact]
  public async Task GetLoaderSupport_ReadsTheFileOfLeviLamina_Once() {
    List<string> urls = [];
    ModCatalogClient client = new((url, _) => {
      urls.Add(url);
      return Task.FromResult("""
          {
            "id": "github.com/LiteLDev/LeviLamina",
            "versions": [ {
              "version": "26.60.7",
              "variants": { "": [ {
                "side": "server", "platform": "win-x64",
                "deps": {"github.com/LiteLDev/bds": "1.26.60"}
              } ] }
            } ]
          }
          """);
    });

    LoaderSupport support = await client.GetLoaderSupportAsync(TestContext.Current.CancellationToken);

    Assert.Equal(
        ["https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json"], urls);
    Assert.True(support.Supports("1.26.60"));
    Assert.False(support.Supports("1.26.61"));
  }

  /// The versions of LeviLamina for a game, as the real file of LeviLamina tells them: those
  /// that are not prereleases first, each in the order of the file; the loader for the game is
  /// the first of them (prot/lip-catalog.7.scd, "Compatibility of the server").
  [Fact]
  public async Task LoaderSupport_OfTheRealFileOfLeviLamina_ListsTheVersionsForAGame() {
    LoaderSupport support = new(await CatalogConformanceTests.ReadFile(
        "mods/github.com/LiteLDev/LeviLamina/index.json"));

    Assert.Equal(
        ["26.60.14", "26.60.13", "26.60.12", "26.60.11", "26.60.10", "26.60.9", "26.60.8",
          "26.60.7", "26.60.6", "26.60.5", "26.60.4", "26.60.3", "26.60.2", "26.60.1", "26.60.0"],
        support.VersionsFor(SemVersion.Parse("1.26.60")));
    Assert.Equal("26.60.14", support.VersionFor("1.26.60"));
    // The releases before the prereleases that are newer than them.
    Assert.Equal(
        ["1.7.7", "1.7.6", "1.8.0-rc.2", "1.8.0-rc.1"],
        support.VersionsFor(SemVersion.Parse("1.21.124")));
    Assert.Equal(
        ["1.2.1", "1.2.0", "1.2.0-rc.2", "1.2.0-rc.1"],
        support.VersionsFor(SemVersion.Parse("1.21.70")));
    // LeviLamina 26.20.0 is for 1.26.10, as the file says.
    Assert.Equal("26.20.0", support.VersionsFor(SemVersion.Parse("1.26.10"))[0]);
    Assert.True(support.IsFor("26.20.0", SemVersion.Parse("1.26.10")));
    Assert.False(support.IsFor("26.20.0", SemVersion.Parse("1.26.20")));
    // Versions that depend on another server are for no game.
    Assert.Empty(support.VersionsFor(SemVersion.Parse("1.20.30")));
    Assert.DoesNotContain("0.4.2", support.Versions);
    Assert.Equal("26.60.14", support.Versions[0]);
    Assert.Equal("1.8.0-rc.2", support.Versions.First(v => v.Contains('-')));
  }

  [Theory]
  // A featured tag by its name in any language.
  [InlineData("经济", "LegacyMoney")]
  [InlineData("經濟", "LegacyMoney")]
  [InlineData("Economy", "LegacyMoney")]
  [InlineData("实用", "Arke")]
  // Words are split at white space and at , ， 、; every one must match.
  [InlineData("liteldev，经济", "LegacyMoney")]
  [InlineData("liteldev、领地", "")]
  // Licenses are not searched.
  [InlineData("MIT", "")]
  [InlineData("permissive", "")]
  public async Task Select_MatchesTheNamesOfFeaturedTagsInEveryLanguage(
      string search, string expected) {
    CatalogIndex index = await ReadIndex();

    IReadOnlyList<CatalogMod> mods = CatalogQuery.Select(
        index, search, CatalogFilter.For(null), CatalogSort.Relevance);

    Assert.Equal(expected, string.Join(",", mods.Select(mod => mod.Name)));
  }

  [Fact]
  public void Scores_WeighTheFieldsAndHowWellTheyMatch() {
    CatalogMod mod = new(
        "github.com/acme/pack-tools", "Pack Tools", "Tools for packs, and a toolbox", "acme",
        ["utility"], ["server"], [], [], new Dictionary<string, string>(), 0, null, null, 0, "");
    CatalogIndex index = new([mod]);

    // "pack": a whole word of the name (3 × 3) and of the path, before a "-" (3 × 2), and the
    // start of "packs" in the description (2 × 1).
    Assert.Equal(17, CatalogQuery.Scores(index, "pack")![mod]);
    // "tool": the start of a word of the name (2 × 3), of the path (2 × 2) and of the
    // description (2 × 1).
    Assert.Equal(12, CatalogQuery.Scores(index, "tool")![mod]);
    // Both words, "tools" a whole word everywhere (9 + 6 + 3), and the name as a whole: 100.
    Assert.Equal(17 + 18 + 100, CatalogQuery.Scores(index, " Pack TOOLS ")![mod]);
    Assert.Null(CatalogQuery.Scores(index, "  "));
  }

  /// Compares doubles to nine decimals.
  private sealed class FloatingComparer : IEqualityComparer<double> {
    public bool Equals(double x, double y) => Math.Abs(x - y) < 1e-9;

    public int GetHashCode(double obj) => 0;
  }
}
