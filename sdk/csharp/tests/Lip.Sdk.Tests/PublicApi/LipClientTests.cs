using System.Text;
using Lip.Sdk.Catalog;
using Lip.Sdk.Config;
using Lip.Sdk.CurseForge;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.Ids;
using Lip.Sdk.ModConfig;
using Lip.Sdk.Modpack;
using Lip.Sdk.PackageFile;
using Lip.Sdk.ServerFiles;
using Lip.Sdk.Sources;
using Lip.Sdk.Versions;
using CatalogApi = Lip.Sdk.Catalog.Catalog;
using ConfigApi = Lip.Sdk.Config.Config;
using CurseForgeApi = Lip.Sdk.CurseForge.CurseForge;
using IdsApi = Lip.Sdk.Ids.Ids;
using ModConfigApi = Lip.Sdk.ModConfig.ModConfig;
using PackageFileApi = Lip.Sdk.PackageFile.PackageFile;
using ServerFilesApi = Lip.Sdk.ServerFiles.ServerFiles;
using SourcesApi = Lip.Sdk.Sources.Sources;
using VersionsApi = Lip.Sdk.Versions.Versions;

namespace Lip.Sdk.Tests.PublicApi;

/// Black-box acceptance tests exercising the aligned lip-sdk(3) public API surface across all 13
/// modules.
public sealed class LipSdkPublicApiTests : IDisposable {
  private readonly string _root =
      Directory.CreateTempSubdirectory("lip-sdk-public-api-").FullName;

  public void Dispose() {
    if (Directory.Exists(_root)) {
      Directory.Delete(_root, recursive: true);
    }
  }

  [Fact]
  public void Ids_SpecLinkAndDependencyClassification_WorkEndToEnd() {
    Assert.True(IdsApi.IsValidId("github.com/LiteLDev/LeviLamina"));
    Assert.True(IdsApi.IsValidVariant(""));
    Assert.True(IdsApi.IsValidVariant("client"));
    Assert.Equal("github.com/liteldev/levilamina", IdsApi.PackageKey("github.com/LiteLDev/LeviLamina"));
    Assert.Equal("github.com/a/b#x", IdsApi.Identity("github.com/a/b", "x"));
    Assert.Equal("mcmod/foo", IdsApi.DisplayId("levimc.internal/mcmod/foo"));

    PackageSpec? spec = IdsApi.ParseSpec("LeviLamina#client@1.0.0");
    Assert.NotNull(spec);
    Assert.Equal("github.com/LiteLDev/LeviLamina", spec.Id);
    Assert.Equal("client", spec.Variant);
    Assert.Equal("1.0.0", spec.Version);

    DependencyKey dep = IdsApi.ClassifyDependency("bds#linux", "1.21.130");
    Assert.Equal("virtual", dep.Kind);
    Assert.True(dep.Short);
    Assert.Equal("github.com/LiteLDev/minecraft", dep.Id);
    Assert.Equal("linux", dep.BuildHint);
    Assert.Equal("github.com/LiteLDev/minecraft#linux", dep.Canonical);

    DeepLink link = IdsApi.ParseLink("levimc://install/github.com/owner/repo?version=1.2.3&side=server");
    Assert.Equal("github.com/owner/repo@1.2.3", link.PackageArgument());
    Assert.Equal(
        "levimc://install/github.com/owner/repo?version=1.2.3&side=server",
        IdsApi.FormatLink(link));
    Assert.True(IdsApi.IsLink("levimc://install/github.com/owner/repo"));
    Assert.Equal(
        "levimc://install/github.com/owner/repo",
        IdsApi.LinkFromArgs(["--uri", "levimc://install/github.com/owner/repo"]));
  }

  [Fact]
  public void Versions_ParseCompareSatisfiesAndGame_WorkEndToEnd() {
    SemVer? v = VersionsApi.Parse("1.2.3-beta.1+build.5");
    Assert.NotNull(v);
    Assert.Equal((1L, 2L, 3L), (v.Major, v.Minor, v.Patch));
    Assert.Equal(["beta", "1"], v.Prerelease);
    Assert.Equal(["build", "5"], v.Build);
    Assert.True(VersionsApi.Compare("1.2.3", "1.2.4") < 0);
    Assert.True(VersionsApi.IsPrerelease("1.0.0-rc.1"));
    Assert.True(VersionsApi.IsStable("1.0.0"));
    Assert.True(VersionsApi.Satisfies("1.2.3", "^1.0.0"));

    GameVersion? g = VersionsApi.ParseGame("1.21.132.1");
    Assert.NotNull(g);
    Assert.Equal("1.21.132", g.Release);
    Assert.Equal("1.21.132-patch.1", g.Patch);
    Assert.True(VersionsApi.GameSatisfies(g, "1.21.132"));
    Assert.True(VersionsApi.GameSatisfies(g, "1.21.132-patch.1"));
    Assert.True(VersionsApi.GamesEqual("1.21.132.1", "1.21.132.01"));
  }

  [Fact]
  public void CurseForge_FileVersionAndFileGroups_WorkEndToEnd() {
    Assert.Equal("42.0.0", CurseForgeApi.FileVersion(42, 1));
    Assert.Equal("42.0.0-beta", CurseForgeApi.FileVersion(42, 2));
    Assert.Equal("42.0.0-alpha", CurseForgeApi.FileVersion(42, 3));

    DateTimeOffset t = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    IReadOnlyDictionary<long, IReadOnlyList<long>> groups = CurseForgeApi.FileGroups([
      new CurseForgeFile(10, "MyPack_BP_v1.mcpack", 1, ["1.21.0"], t),
      new CurseForgeFile(20, "MyPack_RP_v1.mcpack", 1, ["1.21.0"], t.AddMinutes(5)),
    ]);
    Assert.Equal([10L, 20L], groups[10]);
    Assert.Equal([10L, 20L], groups[20]);
  }

  [Fact]
  public async Task PackageFile_InitParseAndDraft_WorkEndToEnd() {
    PackageFileDocument doc = await PackageFileApi.InitAsync(
        _root, new InitOptions("github.com/owner/repo"), TestContext.Current.CancellationToken);
    Assert.Equal("github.com/owner/repo", doc.Id);
    Assert.Equal("0.1.0", doc.Version);
    Assert.NotNull(doc.SelectEntry("", "server", "win-x64"));

    byte[] serialized = doc.Serialize();
    PackageFileDocument reparsed = PackageFileApi.Parse(serialized);
    Assert.Equal(doc.Id, reparsed.Id);

    Draft draft = PackageFileApi.Draft(serialized);
    draft.Set("version", "\"2.0.0\"");
    Assert.Empty(draft.Check());
    PackageFileDocument saved = PackageFileApi.Parse(draft.Save());
    Assert.Equal("2.0.0", saved.Version);
  }

  [Fact]
  public void ServerFiles_PropertiesAndPlayerLists_WorkEndToEnd() {
    Assert.NotEmpty(ServerFilesApi.Properties);
    ServerProperties props = ServerFilesApi.ParseProperties(
        "server-name=Old\nallow-cheats=false\n# Allowed values: \"true\" or \"false\"\n");
    Assert.Equal("Old", props.Get("server-name"));
    props.Set("server-name", "New");
    props.Set("allow-cheats", "true");
    Assert.Contains("server-name=New", props.Serialize(), StringComparison.Ordinal);
    Assert.Contains("allow-cheats=true", props.Serialize(), StringComparison.Ordinal);

    string allow = ServerFilesApi.AddPlayer(
        "[]", "allowlist", new Player("Steve", "12345", null));
    Assert.Contains("Steve", allow, StringComparison.Ordinal);
    string removed = ServerFilesApi.RemovePlayer(allow, "allowlist", "steve");
    Assert.DoesNotContain("Steve", removed, StringComparison.Ordinal);
  }

  [Fact]
  public async Task ModConfig_ReadEditSave_WorksEndToEnd() {
    string modDir = Path.Join(_root, "mods", "demo");
    Directory.CreateDirectory(modDir);
    File.WriteAllText(Path.Join(modDir, "config.json"), """{ "enabled": false, "limit": 5 }""");
    HostServices host = new(TestEnvironment.Instance);
    SchemaSource source = new(modDir, host);

    Assert.Equal(["config.json"], ModConfigApi.Files(modDir));
    ReadResult read = await ModConfigApi.ReadAsync(
        source, "config.json", TestContext.Current.CancellationToken);
    ConfigEditor editor = ModConfigApi.Edit(source, "config.json", read);
    editor.Set("/enabled", new Node("boolean", "true", true, [], []));
    await ModConfigApi.SaveAsync(
        source, "config.json", editor.Value, TestContext.Current.CancellationToken);

    ReadResult reread = await ModConfigApi.ReadAsync(
        source, "config.json", TestContext.Current.CancellationToken);
    Assert.True(reread.Value.Children[0].Bool);
  }

  [Fact]
  public async Task Sources_Directory_ListsAndOpensFiles() {
    File.WriteAllText(Path.Join(_root, "hello.txt"), "world");
    using IArchiveSource src = SourcesApi.Directory(_root);
    Assert.Equal(["hello.txt"], src.Files());
    byte[] bytes = await src.OpenAsync("hello.txt", TestContext.Current.CancellationToken);
    Assert.Equal("world", Encoding.UTF8.GetString(bytes));
  }

  [Fact]
  public void Catalog_FacetsAndSearch_WorkEndToEnd() {
    Package p = new(
        "github.com/owner/demo", "Demo Mod", "A helpful tool", "owner",
        "https://github.com/owner/demo", "MIT", "permissive", ["utility"],
        ["server"], ["win-x64"], new Dictionary<string, string>(),
        10, 100, 0.1, 30, "2026-01-01T00:00:00Z", "2025-01-01T00:00:00Z",
        0, ["mod"], false, new Games(["1.21.130"], null), [], [], "", []);

    Facets facets = CatalogApi.Facets([p]);
    Assert.Equal(["mod"], facets.Category);
    Assert.Equal(["1.21.130"], facets.GameVersions);
    Assert.Equal(["utility"], facets.Tags);
    Assert.Equal(["owner"], facets.Authors);

    IReadOnlyList<Package> found = CatalogApi.Search(
        [p],
        new Query("demo", ["mod"], ["1.21.130"], new Facet(["utility"], []), ["permissive"], [], [], null, null, "relevance"));
    Assert.Single(found);
  }

  [Fact]
  public void Config_ProxyAndRegion_WorkEndToEnd() {
    Assert.True(ConfigApi.IsMainlandChina("Asia/Shanghai", []));
    Assert.False(ConfigApi.IsMainlandChina("UTC", ["en_US"]));
    Assert.Equal(
        "https://gh-proxy.org/https://github.com",
        ConfigApi.EffectiveGithubProxy(null, configured: false, inMainlandChina: true));
    Assert.Equal(
        "",
        ConfigApi.EffectiveGithubProxy("", configured: true, inMainlandChina: true));
    Assert.Equal(
        "https://example.com/https://github.com/a/b",
        ConfigApi.Rewrite("https://example.com", new Uri("https://github.com/a/b"))?.AbsoluteUri);
  }
}
