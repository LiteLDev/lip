using Lip.Sdk.Catalog;
using InstallPlan = Lip.Sdk.Catalog.InternalInstallPlan;
using InstallState = Lip.Sdk.Catalog.InternalInstallState;
using SetupTarget = Lip.Sdk.Catalog.InternalSetupTarget;

namespace Lip.Sdk.Tests.Catalog;

/// Installing from the catalogue and setting up an instance (prot/lip-catalog.7.scd).
public class InstallPlannerTests {
  private static readonly LoaderDb _db = new([
    new("1.21.50.07", ["1.2.0", "1.1.0"]),
    new("1.21.60.10", ["1.3.0-rc.1", "1.2.1"]),
  ]);

  private static CatalogFile File(
      string version, string[]? loader = null, string[]? game = null, string[]? games = null) =>
      new(version, !VersionOrder.IsStable(version), new Dictionary<string, string>(),
          loader ?? [], game ?? [], new Dictionary<string, string>(), games ?? [], false);

  private static CatalogVariant Variant(params CatalogFile[] files) =>
      new("", "github.com/a/b", files);

  [Fact]
  public void Decide_NoVersion_PicksTheNewestStableThatRunsOnTheGame() {
    CatalogVariant variant = Variant(
        File("2.0.0", loader: [">=1.3.0"]), File("1.1.0", loader: ["~1.2.0"]),
        File("1.0.0", loader: ["~1.1.0"]));

    InstallPlan plan = Decide(variant, game: "1.21.50.7");

    Assert.Equal("1.1.0", plan.Version);
    Assert.True(plan.GameCompatible);
    Assert.True(plan.NeedsLoader);
    Assert.Equal("1.2.0", plan.LoaderVersion);
    Assert.Equal(InstallPlanner.ActionInstall, plan.Action);
    Assert.Null(plan.Blocker);
  }

  [Fact]
  public void Decide_UnknownVersion_IsBlocked() {
    InstallPlan plan = Decide(Variant(File("1.0.0")), version: "9.9.9");

    Assert.Equal(InstallPlanner.BlockVersionNotFound, plan.Blocker);
  }

  [Fact]
  public void Decide_WithoutTheLoaderList_IsBlocked() {
    InstallPlan plan = InstallPlanner.Decide(new InstallPlanInput(
        Variant(File("1.0.0", loader: ["*"])), GameVersion: "1.21.50.07"));

    Assert.Equal(InstallPlanner.BlockLoaderDbUnavailable, plan.Blocker);
  }

  [Fact]
  public void Decide_GameOutOfTheGameRanges_IsBlocked() {
    InstallPlan plan = Decide(Variant(File("1.0.0", game: [">=1.21.60"])), game: "1.21.50.07");

    Assert.False(plan.GameCompatible);
    Assert.Equal(InstallPlanner.BlockGameUnsupported, plan.Blocker);
  }

  [Theory]
  [InlineData("0.9.0", true, InstallPlanner.ActionUpgrade)]
  [InlineData("2.0.0", true, InstallPlanner.ActionDowngrade)]
  [InlineData("1.0.0", false, InstallPlanner.ActionPromote)]
  [InlineData("1.0.0", true, InstallPlanner.ActionReinstall)]
  public void Decide_Installed_SaysWhatHappens(string installed, bool isExplicit, string action) {
    InstallPlan plan = InstallPlanner.Decide(new InstallPlanInput(
        Variant(File("1.0.0")), Package: new InstallState(true, isExplicit, installed)));

    Assert.Equal(action, plan.Action);
  }

  [Fact]
  public void SetupTargetOf_LoaderRanges_TakesTheNewestStableLoaderAndItsNewestGame() {
    SetupTarget? target = InstallPlanner.SetupTargetOf([">=1.2.0-0"], [], _db, []);

    Assert.Equal(new SetupTarget("1.21.60.10", "1.2.1"), target);
  }

  [Fact]
  public void SetupTargetOf_Unavailable_SkipsTheGame() {
    SetupTarget? target = InstallPlanner.SetupTargetOf(
        [">=1.2.0"], [], _db, [],
        GameVersionLists.CanSetUp([new GameVersionEntry("1.21.50.7", false)]));

    Assert.Equal(new SetupTarget("1.21.50.07", "1.2.0"), target);
  }

  [Fact]
  public void SetupTargetOf_GameRangesOnly_TakesTheNewestGameAndNoLoader() {
    string[] games = GameVersionLists.SetupGames([
      new GameVersionEntry("1.21.70.20", true),
      new GameVersionEntry("1.21.60.10", false),
      new GameVersionEntry("1.21.50.07", false),
    ]).ToArray();

    SetupTarget? target = InstallPlanner.SetupTargetOf([], ["<1.21.60"], null, games);

    Assert.Equal(new SetupTarget("1.21.50.07", null), target);
  }

  [Fact]
  public async Task Of_WithLookup_InheritsTheRangesOfADependency() {
    static string File(string id, string deps) => $$$"""
        {"id": "{{{id}}}", "versions": [{"version": "1.0.0", "format": 4, "variants": {"": [
          {"side": "client", "platform": "win-x64", "deps": {{{deps}}}}]}}]}
        """;
    Dictionary<string, string> files = new() {
      ["github.com/a/a"] = File("github.com/a/a", """{"github.com/a/b": "^1.0.0"}"""),
      ["github.com/a/b"] = File("github.com/a/b", """{"LeviLamina": ">=1.2.0", "minecraft": "1.21.50"}"""),
    };
    ModCatalogClient client = new((url, _) => Task.FromResult(
        files[url[ModCatalogClient.BaseUrl.Length..^"/index.json".Length]]));
    Dictionary<string, CatalogDetail> details = [];
    foreach (string id in files.Keys) {
      details[id] = await client.GetDetailAsync(id, TestContext.Current.CancellationToken);
    }

    CatalogVariant variant = Assert.Single(CatalogVariants.Of(
        details["github.com/a/a"], "client", "win-x64", details.GetValueOrDefault));

    CatalogFile file = Assert.Single(variant.Files);
    Assert.True(file.Inherited);
    Assert.Equal([">=1.2.0"], file.LoaderRanges);
    Assert.Equal(["1.21.50"], file.GameRanges);
    Assert.Equal(
        InstallPlanner.BlockGameUnsupported, Decide(variant, game: "1.21.60.10").Blocker);
  }

  private static InstallPlan Decide(CatalogVariant variant, string version = "", string game = "") =>
      InstallPlanner.Decide(new InstallPlanInput(variant, version, game, _db));
}
