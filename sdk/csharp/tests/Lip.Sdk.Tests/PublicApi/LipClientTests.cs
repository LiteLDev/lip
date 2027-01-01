using System.Text;
using Lip.Sdk.Internal.Config;
using Lip.Sdk.Internal.Engine;
using Lip.Sdk.Internal.Ids;
using Lip.Sdk.Internal.Sources;
using Lip.Sdk.Internal.Storage;
using Lip.Sdk.Internal.Versions;

namespace Lip.Sdk.Tests.PublicApi;

/// Black-box acceptance tests exercising the aligned lip-sdk(3) public API surface across all 7
/// core modules.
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
    Assert.True(LipClient.IsValidId("github.com/LiteLDev/LeviLamina"));
    Assert.True(LipClient.IsValidVariant(""));
    Assert.True(LipClient.IsValidVariant("client"));
    Assert.Equal("github.com/liteldev/levilamina", LipClient.PackageKey("github.com/LiteLDev/LeviLamina"));
    Assert.Equal("github.com/a/b#x", LipClient.Identity("github.com/a/b", "x"));
    Assert.Equal("mcmod/foo", LipClient.DisplayId("levimc.internal/mcmod/foo"));

    PackageSpec? spec = LipClient.ParseSpec("LeviLamina#client@1.0.0");
    Assert.NotNull(spec);
    Assert.Equal("github.com/LiteLDev/LeviLamina", spec.Id);
    Assert.Equal("client", spec.Variant);
    Assert.Equal("1.0.0", spec.Version);

    DependencyKey dep = LipClient.ClassifyDependency("bds#linux", "1.21.130");
    Assert.Equal("virtual", dep.Kind);
    Assert.True(dep.Short);
    Assert.Equal("github.com/LiteLDev/minecraft", dep.Id);
    Assert.Equal("linux", dep.BuildHint);
    Assert.Equal("github.com/LiteLDev/minecraft#linux", dep.Canonical);

    DeepLink link = LipClient.ParseLink("levimc://install/github.com/owner/repo?version=1.2.3&side=server");
    Assert.Equal("github.com/owner/repo@1.2.3", link.PackageArgument());
    Assert.Equal(
        "levimc://install/github.com/owner/repo?version=1.2.3&side=server",
        link.Format());
    Assert.True(LipClient.IsLink("levimc://install/github.com/owner/repo"));
    Assert.Equal(
        "levimc://install/github.com/owner/repo",
        LipClient.LinkFromArgs(["--uri", "levimc://install/github.com/owner/repo"]));
  }

  [Fact]
  public void Versions_ParseCompareSatisfiesAndGame_WorkEndToEnd() {
    SemVer? v = LipClient.ParseVersion("1.2.3-beta.1+build.5");
    Assert.NotNull(v);
    Assert.Equal((1L, 2L, 3L), (v.Major, v.Minor, v.Patch));
    Assert.Equal(["beta", "1"], v.Prerelease);
    Assert.Equal(["build", "5"], v.Build);
    Assert.True(LipClient.CompareVersions("1.2.3", "1.2.4") < 0);
    Assert.True(LipClient.IsPrerelease("1.0.0-rc.1"));
    Assert.True(LipClient.IsStable("1.0.0"));
    Assert.True(LipClient.Satisfies("1.2.3", "^1.0.0"));

    GameVersion? g = LipClient.ParseGameVersion("1.21.132.1");
    Assert.NotNull(g);
    Assert.Equal("1.21.132", g.Release);
    Assert.Equal("1.21.132-patch.1", g.Patch);
    Assert.True(g.Satisfies("1.21.132"));
    Assert.True(g.Satisfies("1.21.132-patch.1"));
    Assert.True(LipClient.GamesEqual("1.21.132.1", "1.21.132.01"));
  }

  [Fact]
  public async Task PackageFile_InitAndParse_WorkEndToEnd() {
    PackageFile doc = await LipClient.InitPackageAsync(
        _root, new InitOptions("github.com/owner/repo"), TestContext.Current.CancellationToken);
    Assert.Equal("github.com/owner/repo", doc.Id);
    Assert.Equal("0.1.0", doc.Version);
    Assert.NotNull(doc.SelectEntry("", "server", "win-x64"));

    byte[] serialized = doc.Serialize();
    PackageFile reparsed = LipClient.ParsePackageFile(serialized);
    Assert.Equal(doc.Id, reparsed.Id);
  }

  [Fact]
  public async Task Sources_Directory_ListsAndOpensFiles() {
    File.WriteAllText(Path.Join(_root, "hello.txt"), "world");
    using IStreamArchiveReader src = LipClient.OpenDirectory(_root);
    Assert.Equal(["hello.txt"], src.Files());
    byte[] bytes = await src.OpenAsync("hello.txt", TestContext.Current.CancellationToken);
    Assert.Equal("world", Encoding.UTF8.GetString(bytes));
  }

  [Fact]
  public void Config_ProxyAndRegion_WorkEndToEnd() {
    Assert.True(LipClient.IsMainlandChina("Asia/Shanghai", []));
    Assert.False(LipClient.IsMainlandChina("UTC", ["en_US"]));
    Assert.Equal("https://example.com", LipClient.NormalizeGithubProxy(" https://example.com/ "));
    Assert.True(LipClient.IsValidGithubProxy(""));
    Assert.False(LipClient.IsValidGithubProxy("example.com/mirror"));
    Assert.Equal(
        "https://example.com/https://github.com/a/b",
        LipClient.RewriteGithubUrl("https://example.com", new Uri("https://github.com/a/b"))?.AbsoluteUri);
  }
}
