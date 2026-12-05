using Lip.Core.Catalog;
using Lip.Core.Mcmod;
using Semver;

namespace Lip.Core.Tests.Catalog;

/// The catalogue (protocol/lip-tui.md, "Catalogue").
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
            "gameVersions": ["1.26.60", "1.26.51"],
            "deps": {"github.com/LiteLDev/LeviLamina": "26.60.*"},
            "stars": 12, "downloads": 55912,
            "updated": "2026-11-03T13:14:02Z", "created": "2023-12-29T13:10:56Z",
            "license": "MIT",
            "url": "https://levimc.org/mods/github.com/LiteLDev/LegacyMoney/", "requiredBy": 3
          },
          {
            "id": "github.com/IceBlcokMC/PLand", "name": "PLand", "owner": "IceBlcokMC",
            "description": "基于 LeviLamina 的领地系统", "tags": ["land", "pland", "Server"],
            "side": ["server"], "platform": ["win-x64"], "stars": 35, "license": "LGPL-3.0",
            "deps": {
              "github.com/LiteLDev/LeviLamina": "26.60.*",
              "github.com/LiteLDev/LegacyMoney#lib": "0.23.*"
            },
            "updated": "2026-11-04T00:00:00Z", "created": "2024-06-01T00:00:00Z"
          },
          {
            "id": "github.com/LiteLDev/Arke", "name": "Arke", "owner": "LiteLDev",
            "description": "Shader packs", "tags": ["shader"], "side": ["client"],
            "platform": ["win-x64"], "stars": 63, "downloads": 0,
            "updated": "2026-11-08T03:02:57Z", "created": "2026-11-07T05:55:46Z"
          },
          {"id": "github.com/LiteLDev/Arke", "name": "Duplicate"},
          {"name": "No id"}
        ]
      }
      """;

  private static async Task<CatalogIndex> ReadIndex() =>
      await new ModCatalogClient((_, _) => Task.FromResult(Index)).GetIndex(
          TestContext.Current.CancellationToken);

  [Fact]
  public async Task GetIndex_ReadsTheModsOfIndexJson_OnceEach() {
    List<string> urls = [];
    ModCatalogClient client = new((url, _) => {
      urls.Add(url);
      return Task.FromResult(Index);
    });

    CatalogIndex index = await client.GetIndex(TestContext.Current.CancellationToken);

    Assert.Equal(["https://levimc.org/api/v4/mods/index.json"], urls);
    Assert.Equal(["LegacyMoney", "PLand", "Arke"], index.Mods.Select(mod => mod.Name));
    CatalogMod money = index.Mods[0];
    Assert.Equal("github.com/LiteLDev/LegacyMoney", money.Id);
    Assert.Equal(["server", "client"], money.Sides);
    Assert.Equal("26.60.*", money.Dependencies["github.com/LiteLDev/LeviLamina"]);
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

    CatalogDetail detail = await client.GetDetail(
        "github.com/LiteLDev/LegacyMoney", TestContext.Current.CancellationToken);

    Assert.Equal(
        ["https://levimc.org/api/v4/mods/github.com/LiteLDev/LegacyMoney/index.json"], urls);
    Assert.Equal("MIT", detail.License);
    Assert.Equal("0.23.1", detail.LatestVersion);
    Assert.Equal("English", detail.Readme);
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

  [Theory]
  [InlineData("not json")]
  [InlineData("[]")]
  public async Task GetDetail_NotTheFileOfAMod_IsUnavailable(string content) {
    ModCatalogClient client = new((_, _) => Task.FromResult(content));

    await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
        client.GetDetail("github.com/a/b", TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task GetIndex_RequestFails_IsUnavailable() {
    ModCatalogClient client = new((_, _) => throw new HttpRequestException("no network"));

    CatalogUnavailableException exception =
        await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
            client.GetIndex(TestContext.Current.CancellationToken));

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
  [InlineData("permissive,weak-copyleft", "", "", "PLand,LegacyMoney")]
  [InlineData("none", "", "", "Arke")]
  [InlineData("copyleft", "", "", "")]
  // Depending on every included package, in any case and variant, and on no excluded one.
  [InlineData("", "github.com/liteldev/levilamina", "", "PLand,LegacyMoney")]
  [InlineData("", "github.com/liteldev/levilamina,github.com/liteldev/legacymoney", "", "PLand")]
  [InlineData("", "", "github.com/liteldev/legacymoney", "Arke,LegacyMoney")]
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
  // Without a search, the most popular first: PLand and Arke rank second by stars or by
  // downloads (PLand has no count, which is none), LegacyMoney third by stars.
  [InlineData("", "server", null, CatalogSort.Relevance, "PLand,LegacyMoney")]
  [InlineData("", null, null, CatalogSort.Popularity, "PLand,Arke,LegacyMoney")]
  [InlineData("", null, null, CatalogSort.Updated, "Arke,PLand,LegacyMoney")]
  [InlineData("", null, null, CatalogSort.Newest, "Arke,PLand,LegacyMoney")]
  [InlineData("", "client", null, CatalogSort.Relevance, "Arke,LegacyMoney")]
  [InlineData("", null, "management", CatalogSort.Relevance, "PLand")]
  [InlineData("领地", null, null, CatalogSort.Relevance, "PLand")]
  // Equal matches, ranked among the mods that match: each is first by one count and second
  // by the other, so the id decides.
  [InlineData("liteldev", null, null, CatalogSort.Relevance, "Arke,LegacyMoney")]
  [InlineData("liteldev shader", null, null, CatalogSort.Relevance, "Arke")]
  [InlineData("economy", null, null, CatalogSort.Relevance, "LegacyMoney")]
  // The name before the description.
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
      string id, int stars, long? downloads = null, int updated = 0, int created = 0,
      CatalogSource source = CatalogSource.LeviMC, double percentile = 0) =>
      new(id, id, "", "", [], ["server"], [], [], new Dictionary<string, string>(), stars,
          updated == 0 ? null : new DateTimeOffset(2026, 1, updated, 0, 0, 0, TimeSpan.Zero),
          created == 0 ? null : new DateTimeOffset(2025, 1, created, 0, 0, 0, TimeSpan.Zero),
          0, "") {
        Downloads = downloads,
        Source = source,
        RankPercentile = percentile,
      };

  [Fact]
  public void Percentiles_TakeTheLowerOfTheRanksByStarsAndByDownloads() {
    IReadOnlyList<double> percentiles = CatalogPopularity.Percentiles([
      Mod("a", 99, 1000),  // first by stars, second by downloads
      Mod("b", 99, 10),    // first by stars, third by downloads
      Mod("c", 50, 5000),  // first by downloads, third by stars
      Mod("d", 0),         // no count of downloads is none: last by both
    ]);

    // Ranks are how many mods have more: tied mods share theirs.
    Assert.Equal([0.25, 0.5, 0.5, 0.75], percentiles);
    Assert.Empty(CatalogPopularity.Percentiles([]));
  }

  [Fact]
  public async Task GetIndex_GivesEveryModItsRankAndItsPopularity() {
    CatalogIndex index = await ReadIndex();

    // LegacyMoney is third by stars; PLand second by stars and, without a count, second by
    // downloads with Arke, which is first by stars.
    Assert.Equal([2 / 3.0, 1 / 3.0, 1 / 3.0], index.Mods.Select(mod => mod.RankPercentile));
    // PLand before Arke by their ids, then LegacyMoney: 1 - place / 3.
    Assert.Equal(
        [1 / 3.0, 1, 2 / 3.0], index.Mods.Select(mod => mod.Popularity),
        new FloatingComparer());
  }

  [Theory]
  // The most popular, then the id.
  [InlineData(CatalogSort.Popularity, "b,c,D,a,e")]
  // The last updated, then the most popular, then the id, whatever its case.
  [InlineData(CatalogSort.Updated, "e,b,D,a,c")]
  // The last created, then the most popular, then the id.
  [InlineData(CatalogSort.Newest, "c,b,a,D,e")]
  // Without a search, the most popular.
  [InlineData(CatalogSort.Relevance, "b,c,D,a,e")]
  public void Select_Orders(CatalogSort sort, string expected) {
    CatalogIndex index = new([
      Mod("e", stars: 1, downloads: 1, updated: 9, created: 1),
      Mod("D", stars: 5, downloads: 50, updated: 3, created: 2),
      Mod("c", stars: 5, downloads: 50, updated: 2, created: 9),
      Mod("b", stars: 9, downloads: 90, updated: 3, created: 5),
      Mod("a", stars: 5, downloads: 10, updated: 3, created: 5),
    ]);

    IReadOnlyList<CatalogMod> mods = CatalogQuery.Select(
        index, "", new CatalogFilter(null, [], [], []), sort);

    Assert.Equal(expected, string.Join(',', mods.Select(mod => mod.Id)));
  }

  /// count mods of the catalogue, l0 the most popular, each less popular than the one before.
  private static List<CatalogMod> Levimc(int count) =>
      [.. Enumerable.Range(0, count).Select(i => Mod($"l{i:00}", 100 - i, 100 - i))];

  /// Projects of CurseForge at positions of an order of popularity of total projects.
  private static List<CatalogMod> Projects(int total, params int[] positions) =>
      [
        .. positions.Select(p => Mod(
            $"curseforge.com/{p + 1}", 0, source: CatalogSource.CurseForge,
            percentile: (double)p / total)),
      ];

  [Fact]
  public void Rank_MovesProjectsOfCurseForgeTenPlacesBack() {
    // Twenty mods of the catalogue at 0, 0.05, ... and the first project of CurseForge, at 0.
    CatalogIndex index = new(Levimc(20));
    CurseForgeListing listing = new(Projects(10, 0), Exhausted: true, 1, null);

    CatalogSelection selection = CatalogQuery.Select(
        index, listing, "", CatalogFilter.For(null), CatalogSort.Popularity);

    // The mod of the catalogue at 0 first, then the project, which went past ten more.
    Assert.Equal(21, selection.Mods.Count);
    Assert.Equal("l10", selection.Mods[10].Id);
    Assert.Equal("curseforge.com/1", selection.Mods[11].Id);
    Assert.Equal("l11", selection.Mods[12].Id);
    Assert.False(selection.More);
    // Popularity is 1 - place / count.
    Assert.Equal(1 - (11 / 21.0), selection.Mods[11].Popularity, 9);
  }

  [Fact]
  public void Rank_ProjectsMoveBackPastModsOfTheCatalogueOnly() {
    // Projects in a row keep their order: each moves past the mods of the catalogue after it.
    CatalogPopularity.Ranking ranking = CatalogPopularity.Rank(
        [
          new(0, CatalogSource.CurseForge, "c1"),
          new(0.1, CatalogSource.CurseForge, "c2"),
          new(0.2, CatalogSource.LeviMC, "l1"),
          new(0.3, CatalogSource.LeviMC, "l2"),
        ],
        next: null);

    // l1, l2, c1, c2.
    Assert.Equal([0.5, 0.25, 1, 0.75], ranking.Popularity);
    Assert.All(ranking.Known, Assert.True);
  }

  [Fact]
  public void Select_WhileCurseForgeIsRead_GivesTheModsWhosePlacesAreKnown() {
    CatalogIndex index = new(Levimc(40));
    // The first 2 of 10 projects are read: the next one is at 0.2, so it would rank after the
    // mods of the catalogue up to 0.2, l08, and go 10 places back from there.
    CurseForgeListing listing = new(Projects(10, 0, 1), Exhausted: false, 0.2, null);

    CatalogSelection selection = CatalogQuery.Select(
        index, listing, "", CatalogFilter.For(null), CatalogSort.Popularity);

    Assert.True(selection.More);
    // The places up to l08 are known; the two projects read go after l10 and l11, which are
    // not known yet.
    Assert.Equal(
        [.. Enumerable.Range(0, 9).Select(i => $"l{i:00}")], selection.Mods.Select(m => m.Id));
  }

  [Fact]
  public void Select_Sources_Filter() {
    CatalogIndex index = new(Levimc(2));
    CurseForgeListing listing = new(Projects(2, 0), Exhausted: true, 1, null);

    Assert.Equal(
        ["curseforge.com/1"],
        CatalogQuery.Select(
            index, listing, "", new CatalogFilter(null, [], [], []) {
              Sources = [CatalogSource.CurseForge],
            }, CatalogSort.Popularity).Mods.Select(m => m.Id));
    Assert.Equal(
        ["l00", "l01"],
        CatalogQuery.Select(
            index, listing, "", new CatalogFilter(null, [], [], []) {
              Sources = [CatalogSource.LeviMC],
            }, CatalogSort.Popularity).Mods.Select(m => m.Id));
  }

  [Fact]
  public void MayMatch_TellsWhenNoProjectOfCurseForgeCan() {
    CatalogFilter none = CatalogFilter.For(null);
    Assert.True(none.MayMatch(CatalogSource.CurseForge));
    Assert.False((none with { Sources = [CatalogSource.LeviMC] }).MayMatch(CatalogSource.CurseForge));
    Assert.False((none with { Licenses = ["permissive"] }).MayMatch(CatalogSource.CurseForge));
    Assert.True((none with { Licenses = ["none"] }).MayMatch(CatalogSource.CurseForge));
    Assert.False((none with { IncludeDependencies = ["a"] }).MayMatch(CatalogSource.CurseForge));
    Assert.True((none with { IncludeDependencies = ["a"] }).MayMatch(CatalogSource.LeviMC));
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

  [Fact]
  public void Versions_AreThoseOfTheVariantThatFit_InTheOrderOfTheFile() {
    CatalogDetail detail = new("github.com/acme/Alpha", null, null, "1.3.0", "", [
      Version("1.3.0", $"|server|{Loader} 26.70.*", $"lua|server|{Loader} 26.60.*"),
      Version("1.2.0", $"|server|{Loader} 26.60.*"),
      Version("1.2.0-rc.1", $"|server|{Loader} 26.60.*"),
      Version("1.1.0", $"|server|{Loader} 26.50.*"),
      // A version whose variants the file does not list is of the default variant, and fits.
      Version("1.0.0"),
    ], null);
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
    ], null));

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

    LoaderSupport support = await client.GetLoaderSupport(TestContext.Current.CancellationToken);

    Assert.Equal(
        ["https://levimc.org/api/v4/mods/github.com/LiteLDev/LeviLamina/index.json"], urls);
    Assert.True(support.Supports("1.26.60"));
    Assert.False(support.Supports("1.26.61"));
  }

  /// The names of an interface in Chinese, for the tags and the license families that the
  /// tests search for.
  private static readonly CatalogNames _chinese = new(
      tag => tag switch {
        "economy" => "经济",
        "utility" => "实用",
        _ => CatalogQuery.Label(tag),
      },
      family => family switch {
        "permissive" => "宽松许可",
        "weak-copyleft" => "弱 Copyleft",
        "none" => "无许可证",
        _ => family,
      });

  [Theory]
  // The name of a featured tag as the interface shows it, and its English name all the same.
  [InlineData("经济", "LegacyMoney")]
  [InlineData("实用", "Arke")]
  [InlineData("Economy", "LegacyMoney")]
  // A license family, by the name shown, by its English name and by its id, and a license
  // by its SPDX id or the start of it.
  [InlineData("宽松许可", "LegacyMoney")]
  [InlineData("弱 Copyleft", "PLand")]
  [InlineData("无许可证", "Arke")]
  [InlineData("Permissive", "LegacyMoney")]
  [InlineData("weak copyleft", "PLand")]
  [InlineData("weak-copyleft", "PLand")]
  [InlineData("No license", "Arke")]
  [InlineData("lgpl", "PLand")]
  [InlineData("MIT", "LegacyMoney")]
  // A part of a name of a license family names none: nearly every mod is of one of them.
  [InlineData("permis", "")]
  [InlineData("per", "")]
  [InlineData("许可", "")]
  [InlineData("弱", "")]
  // Every word must match, whatever it matches.
  [InlineData("经济 宽松许可", "LegacyMoney")]
  [InlineData("经济 弱", "")]
  public async Task Select_MatchesTheNamesThatTheUserSees_AsWellAsTheEnglishOnes(
      string search, string expected) {
    CatalogIndex index = await ReadIndex();

    IReadOnlyList<CatalogMod> mods = CatalogQuery.Select(
        index, search, CatalogFilter.For(null), CatalogSort.Relevance, _chinese);

    Assert.Equal(expected, string.Join(",", mods.Select(mod => mod.Name)));
  }

  [Fact]
  public async Task Select_WithoutNames_MatchesTheEnglishNamesOnly() {
    CatalogIndex index = await ReadIndex();

    Assert.Empty(CatalogQuery.Select(
        index, "经济", CatalogFilter.For(null), CatalogSort.Relevance));
    Assert.Equal(
        ["LegacyMoney"],
        CatalogQuery.Select(index, "permissive", CatalogFilter.For(null), CatalogSort.Relevance)
            .Select(mod => mod.Name));
  }

  /// Compares doubles to nine decimals.
  private sealed class FloatingComparer : IEqualityComparer<double> {
    public bool Equals(double x, double y) => Math.Abs(x - y) < 1e-9;

    public int GetHashCode(double obj) => 0;
  }
}
