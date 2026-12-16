using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Mcmod.Resolution;
using Moq;
using Semver;

namespace Lip.Sdk.Tests.Mcmod.Resolution;

/// The package set S (prot/lip-workspace.7.scd, "Valid states") and the installation order
/// (prot/lip-workspace.7.scd, "Operations").
public class GraphSolverTests {
  private const string LeviLamina = "github.com/LiteLDev/LeviLamina";

  private static readonly LipEnvironment s_environment = TestCandidates.Environment;

  [Fact]
  public async Task Solve_SingleRequest_PicksFirstCandidate() {
    // Arrange
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/a/a", ["2.0.0", "1.0.0"]);
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/a/a")], [], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/a/a@2.0.0"], Names(result));
  }

  [Fact]
  public async Task Solve_LeviLaminaWithManyVersionsAndTenMods_PicksNewestCommonVersion() {
    // Arrange
    FakeResolver resolver = new();
    resolver.AddVersions(LeviLamina, [
      .. Enumerable.Range(0, 3).SelectMany(major => Enumerable.Range(0, 100)
          .Select(minor => $"{major}.{minor}.0")).Reverse(),
    ]);

    List<PackageRequest> requests = [];
    for (int i = 0; i < 10; i++) {
      string spec = $"github.com/mods/mod{i}";
      resolver.Add(Package(spec, "2.0.0",
          dependencies: [Dependency(LeviLamina, $">=1.{i * 5}.0 <2.{(i * 5) + 50}.0")]));
      resolver.Add(Package(spec, "1.0.0", dependencies: [Dependency(LeviLamina)]));
      requests.Add(Request(spec));
    }

    // The newest Old needs an ancient LeviLamina, so Old must fall back to 1.0.0.
    resolver.Add(Package("github.com/mods/old", "2.0.0",
        dependencies: [Dependency(LeviLamina, "<1.0.0")]));
    resolver.Add(Package("github.com/mods/old", "1.0.0",
        dependencies: [Dependency(LeviLamina, ">=2.0.0 <3.0.0")]));
    requests.Add(Request("github.com/mods/old"));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(requests, [], s_environment)).Order;

    // Assert
    Assert.Equal($"{LeviLamina}@2.49.0", Names(result)[0]);
    Assert.Contains("github.com/mods/old@1.0.0", Names(result));
    Assert.All(Enumerable.Range(0, 10),
        i => Assert.Contains($"github.com/mods/mod{i}@2.0.0", Names(result)));
    Assert.Equal(12, result.Count);
    Assert.Equal(resolver.Calls.Count, resolver.Calls.Distinct().Count());
  }

  [Fact]
  public async Task Solve_SpeculativeResolver_ReadsAheadEveryRequirementWithinOneScope() {
    // Arrange: a needs b, whose newest version needs a missing package, so b falls back.
    FakeResolver plain = new();
    plain.Add(Package("github.com/a/a", "1.0.0", dependencies: [Dependency("github.com/b/b")]));
    plain.Add(Package("github.com/b/b", "2.0.0", dependencies: [Dependency("github.com/x/missing")]));
    plain.Add(Package("github.com/b/b", "1.0.0", dependencies: [Dependency("github.com/c/c")]));
    plain.Add(Package("github.com/c/c", "1.0.0"));
    SpeculatingResolver speculating = new(plain);

    // Act
    SolvedGraph expected = await new GraphSolver(plain).SolveGraph(
        [Request("github.com/a/a")], [], s_environment);
    SolvedGraph actual = await new GraphSolver(speculating).SolveGraph(
        [Request("github.com/a/a")], [], s_environment);

    // Assert: the same result; every requirement met was read ahead, inside one scope that ended.
    Assert.Equal(Names(expected.Order), Names(actual.Order));
    Assert.Equal(expected.Notes, actual.Notes);
    Assert.Equal(
        ["github.com/a/a", "github.com/b/b", "github.com/x/missing", "github.com/c/c"],
        speculating.Prefetched.Distinct());
    Assert.Equal(1, speculating.Scopes);
    Assert.False(speculating.InScope);
  }

  // Identities (prot/lip-package.7.scd, "Resolution", prot/lip-workspace.7.scd, "Valid states"
  // rule 3)

  [Fact]
  public async Task Solve_DefaultVariantDependsOnItsVariants_SolvesThreeIdentities() {
    // Arrange: the variants of one package file have the identities id and id#variant.
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/t/t", "1.0.0",
        dependencies: [Dependency("github.com/t/t#b"), Dependency("github.com/t/t#a")]));
    resolver.Add(Package("github.com/t/t", "1.0.0", variant: "a"));
    resolver.Add(Package("github.com/t/t", "1.0.0", variant: "b"));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/t/t")], [], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/t/t#a@1.0.0", "github.com/t/t#b@1.0.0", "github.com/t/t@1.0.0"],
        Names(result));
  }

  [Fact]
  public async Task SolveGraph_TwoVariantsRequested_SolvesBothWithSharedDependency() {
    // Arrange
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/t/t", "1.0.0", variant: "a",
        dependencies: [Dependency("github.com/l/l")]));
    resolver.Add(Package("github.com/t/t", "1.0.0", variant: "b",
        dependencies: [Dependency("github.com/l/l")]));
    resolver.AddVersions("github.com/l/l", ["1.0.0"]);
    GraphSolver solver = new(resolver);

    // Act
    SolvedGraph graph = await solver.SolveGraph(
        [Request("github.com/t/t#a"), Request("github.com/t/t#b")], [], s_environment);

    // Assert
    Assert.Equal(["github.com/l/l@1.0.0", "github.com/t/t#a@1.0.0", "github.com/t/t#b@1.0.0"],
        Names(graph.Order));
    Assert.Equal([1, 2], graph.RequestSatisfiers);
    Assert.Empty(graph.Dependencies[0]);
    Assert.Equal([0], graph.Dependencies[1]);
    Assert.Equal([0], graph.Dependencies[2]);
  }

  [Theory]
  [InlineData("", "windows")]
  [InlineData("", "linux")]
  [InlineData("windows", "linux")]
  public async Task SolveGraph_TwoVariantsOfTheServerRequested_Fails(string first, string second) {
    // Arrange: a workspace holds one package of the server (prot/lip-workspace.7.scd,
    // "Valid states", rule 3).
    const string server = "github.com/LiteLDev/bds";
    FakeResolver resolver = new();
    resolver.Add(Package(server, "1.21.0", variant: first));
    resolver.Add(Package(server, "1.21.0", variant: second));
    GraphSolver solver = new(resolver);
    string Source(string variant) => variant == "" ? server : $"{server}#{variant}";

    // Act
    DependencyResolutionException ex = await Assert.ThrowsAsync<DependencyResolutionException>(
        () => solver.SolveGraph(
            [Request(Source(first)), Request(Source(second))], [], s_environment));

    // Assert
    Assert.Contains("are both the server", ex.Message);
  }

  [Fact]
  public async Task SolveGraph_OtherVariantOfTheInstalledServer_Fails() {
    // Arrange
    const string server = "github.com/LiteLDev/bds";
    FakeResolver resolver = new();
    resolver.Add(Package(server, "1.21.0", variant: "windows"));
    GraphSolver solver = new(resolver);

    // Act
    DependencyResolutionException ex = await Assert.ThrowsAsync<DependencyResolutionException>(
        () => solver.SolveGraph(
            [Request($"{server}#windows")], [Package(server, "1.21.0")], s_environment));

    // Assert
    Assert.Contains("You requested minecraft#windows, but minecraft#windows 1.21.0 and minecraft 1.21.0, which is"
        + " installed, are both the server", ex.Message);
    Assert.Contains("A workspace holds one variant of the server only: install minecraft#windows or minecraft,"
        + " not both.", ex.Hints);
  }

  [Fact]
  public async Task SolveGraph_PackageWithTheIdOfTheServerFromAnotherSource_IsNotTheServer() {
    // Arrange: only the source github.com/LiteLDev/bds names packages of the server.
    const string server = "github.com/LiteLDev/bds";
    FakeResolver resolver = new();
    resolver.Add(Package(server, "1.21.0"));
    resolver.Add(Package(server, "1.21.0", source: "https://example.com/bds.zip#linux",
        variant: "linux"));
    GraphSolver solver = new(resolver);

    // Act
    SolvedGraph graph = await solver.SolveGraph(
        [Request(server), Request("https://example.com/bds.zip#linux")], [], s_environment);

    // Assert
    Assert.Equal(2, graph.Order.Count);
  }

  [Theory]
  [InlineData("github.com/x/x")]
  [InlineData("github.com/X/x")]
  public async Task Solve_TwoSourcesOfSameIdentity_Fails(string otherId) {
    // Arrange: a URL whose package file names the package id of a remote repository.
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/x/x", ["1.0.0"]);
    resolver.Add(Package(otherId, "1.0.0", source: "https://example.com/x.zip"));
    GraphSolver solver = new(resolver);

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph(
            [Request("github.com/x/x"), Request("https://example.com/x.zip")], [], s_environment));

    // Assert
    Assert.Contains("You requested https://example.com/x.zip, but github.com/x/x 1.0.0 from"
        + " github.com/x/x@1.0.0 was requested.", exception.Message);
  }

  [Fact]
  public async Task Solve_SameIdentityClash_BacktracksToOtherVersion() {
    // Arrange: A@2 needs a URL package of the identity of B, which is requested at 2.0.0 only;
    // A@1 does not.
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/a/a", "2.0.0",
        dependencies: [Dependency("https://example.com/b.zip")]));
    resolver.Add(Package("github.com/a/a", "1.0.0"));
    resolver.Add(Package("github.com/b/b", "1.0.0", source: "https://example.com/b.zip"));
    resolver.AddVersions("github.com/b/b", ["2.0.0"]);
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/a/a"), Request("github.com/b/b")], [], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/a/a@1.0.0", "github.com/b/b@2.0.0"], Names(result));
  }

  // Mod names (prot/lip-package.7.scd, "Resolution", prot/lip-workspace.7.scd, "Valid states"
  // rule 3)

  [Fact]
  public async Task Solve_ModNameClash_BacktracksToOlderVersion() {
    // Arrange: A@2 is a mod named like B's mod (ignoring case); A@1 has its own mod name.
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/a/a", "2.0.0", mod: "Shared"));
    resolver.Add(Package("github.com/a/a", "1.0.0", mod: "A"));
    resolver.Add(Package("github.com/b/b", "1.0.0", mod: "sHARED"));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/a/a"), Request("github.com/b/b")], [], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/a/a@1.0.0", "github.com/b/b@1.0.0"], Names(result));
  }

  [Fact]
  public async Task Solve_ModNameClashDeepInGraph_BacktracksEarlierChoice() {
    // Arrange: X@2 needs Y, a mod named like the requested Z; X falls back to 1.
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/x/x", "2.0.0", dependencies: [Dependency("github.com/y/y")]));
    resolver.Add(Package("github.com/x/x", "1.0.0"));
    resolver.Add(Package("github.com/y/y", "1.0.0", mod: "Z"));
    resolver.Add(Package("github.com/z/z", "1.0.0", mod: "z"));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/x/x"), Request("github.com/z/z")], [], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/x/x@1.0.0", "github.com/z/z@1.0.0"], Names(result));
  }

  [Fact]
  public async Task Solve_ModNameClashUnavoidable_ListsBlockedCandidates() {
    // Arrange
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/a/a", "1.0.0", mod: "Foo"));
    resolver.Add(Package("github.com/b/b", "1.0.0", mod: "FOO"));
    GraphSolver solver = new(resolver);

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph(
            [Request("github.com/a/a"), Request("github.com/b/b")], [], s_environment));

    // Assert
    Assert.Contains("You requested github.com/b/b, but github.com/b/b 1.0.0 is a mod of the same"
        + " mod name 'FOO' as github.com/a/a 1.0.0, which was requested.", exception.Message);
    Assert.Contains("github.com/b/b and github.com/a/a are mods of the same mod name, so only one"
        + " of them can be installed.", exception.Hints);
  }

  // Messages

  [Fact]
  public async Task Solve_ModNeedsOtherVersionThanRequested_SaysWhichPackageNeedsWhat() {
    // Arrange: every version of a mod (whose tooth.json gives its id in lowercase) needs a
    // LeviLamina other than the requested one.
    const string CrossBind = "github.com/Maskviva/CrossBind";
    const string Id = "github.com/maskviva/crossbind";
    FakeResolver resolver = new();
    resolver.Add(Package(LeviLamina, "26.60.7", source: $"{LeviLamina}@26.60.7"));
    resolver.AddVersions(LeviLamina, ["26.60.7", "26.32.0", "26.20.4"]);
    resolver.Add(Package(Id, "0.2.1", source: CrossBind,
        dependencies: [Dependency(LeviLamina, "26.32.0")]));
    resolver.Add(Package(Id, "0.2.0", source: CrossBind,
        dependencies: [Dependency(LeviLamina, "26.20.4")]));
    resolver.Add(Package(Id, "0.2.0-fix", source: CrossBind,
        dependencies: [Dependency(LeviLamina, "26.20.4")]));
    GraphSolver solver = new(resolver);

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph(
            [Request($"{LeviLamina}@26.60.7"), Request(CrossBind)], [], s_environment));

    // Assert: one reason for every version of the mod, naming it as it was requested.
    Assert.Equal(
        ["github.com/Maskviva/CrossBind 0.2.1, 0.2.0 and 0.2.0-fix need LeviLamina 26.32.0 or"
            + " 26.20.4, but LeviLamina 26.60.7 was requested."],
        exception.Reasons);
    Assert.Equal(
        "Cannot find versions of the packages that work together:\n  - "
            + exception.Reasons[0],
        exception.Message);
    Assert.Equal(
        ["To install github.com/Maskviva/CrossBind, request a version of LeviLamina that it"
            + " supports (such as LeviLamina@26.32.0, or LeviLamina without a version to let lip"
            + " choose one). Otherwise, do not install github.com/Maskviva/CrossBind."],
        exception.Hints);
  }

  [Fact]
  public async Task Solve_TwoModsNeedDifferentVersions_HintsToInstallOne() {
    // Arrange
    FakeResolver resolver = new();
    resolver.AddVersions(LeviLamina, ["2.0.0", "1.0.0"]);
    resolver.Add(Package("github.com/a/a", "1.0.0",
        dependencies: [Dependency(LeviLamina, "2.0.0")]));
    resolver.Add(Package("github.com/b/b", "1.0.0",
        dependencies: [Dependency(LeviLamina, "1.0.0")]));
    GraphSolver solver = new(resolver);

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph(
            [Request("github.com/a/a"), Request("github.com/b/b")], [], s_environment));

    // Assert
    Assert.Contains("github.com/b/b 1.0.0 needs LeviLamina 1.0.0, but LeviLamina 2.0.0 is needed"
        + " by github.com/a/a 1.0.0.", exception.Reasons);
    Assert.Contains("github.com/b/b and github.com/a/a need different versions of LeviLamina, so"
        + " they cannot be installed together. Install only one of them, or versions of them"
        + " that work with the same version of LeviLamina.", exception.Hints);
  }

  [Fact]
  public async Task Solve_NewestVersionNeedsOtherDependency_NotesWhyOlderIsChosen() {
    // Arrange
    const string Engine = "github.com/LiteLDev/LegacyScriptEngine";
    FakeResolver resolver = new();
    resolver.Add(Package(LeviLamina, "26.51.4", source: $"{LeviLamina}@26.51.4"));
    resolver.AddVersions(LeviLamina, ["26.60.7", "26.51.4"]);
    resolver.Add(Package(Engine, "0.23.1", dependencies: [Dependency(LeviLamina, ">=26.60.0")]));
    resolver.Add(Package(Engine, "0.22.4", dependencies: [Dependency(LeviLamina, "<26.60.0")]));
    GraphSolver solver = new(resolver);

    // Act
    SolvedGraph graph = await solver.SolveGraph(
        [Request($"{LeviLamina}@26.51.4"), Request(Engine)], [], s_environment);

    // Assert
    int engine = Array.IndexOf(Names(graph.Order), $"{Engine}@0.22.4");
    Assert.NotNull(graph.Notes);
    Assert.Equal(
        "LegacyScriptEngine 0.22.4 is not the newest version: LegacyScriptEngine 0.23.1 needs"
            + " LeviLamina >=26.60.0, but LeviLamina 26.51.4 was requested.",
        graph.Notes[engine]);
    Assert.Null(graph.Notes[1 - engine]);
  }

  [Fact]
  public async Task Solve_ModAmongFilePackages_DownloadsOnlyItsMcmodAssetOnce() {
    // Arrange: only mods have mod names, read from their asset of type "mcmod".
    FakeResolver resolver = new();
    List<string> downloads = [];
    resolver.Add(Package("github.com/a/a", "1.0.0", mod: "Same", downloads: downloads));
    resolver.Add(Package("github.com/b/b", "1.0.0"));
    resolver.Add(Package("github.com/c/c", "1.0.0"));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/a/a"), Request("github.com/b/b"), Request("github.com/c/c")],
        [],
        s_environment)).Order;

    // Assert
    Assert.Equal(3, result.Count);
    Assert.Equal(["https://example.com/github.com/a/a/1.0.0.mcmod"], downloads);
  }

  [Theory]
  [InlineData("missing")]
  [InlineData("""{ "entry": "x.dll" }""")]
  [InlineData("""{ "name": "bad name" }""")]
  [InlineData("""{ "name": 1 }""")]
  [InlineData("""[ "name" ]""")]
  [InlineData("not json")]
  public async Task Solve_InvalidModManifest_BlocksCandidate(string manifest) {
    // Arrange
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/a/a", "2.0.0", mcmod: manifest == "missing"
        ? WorkspaceHarness.Zip(new() { ["A.dll"] = "" })
        : WorkspaceHarness.Zip(new() { ["manifest.json"] = manifest })));
    resolver.Add(Package("github.com/a/a", "1.0.0", mod: "A"));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/a/a")], [], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/a/a@1.0.0"], Names(result));
  }

  [Fact]
  public async Task Solve_OnlyCandidateHasNoModManifest_FailsNamingIt() {
    // Arrange
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/a/a", "1.0.0",
        mcmod: WorkspaceHarness.Zip(new() { ["A.dll"] = "" })));
    GraphSolver solver = new(resolver);

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph(
            [Request("github.com/a/a")], [], s_environment));

    // Assert
    Assert.Contains("Cannot install github.com/a/a 1.0.0: its asset of type \"mcmod\" has no"
        + " manifest.json", exception.Message);
  }

  [Fact]
  public async Task Solve_McmodAssetCannotBeObtained_BlocksCandidate() {
    // Arrange
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/a/a", "2.0.0", mod: "A", unavailable: true));
    resolver.Add(Package("github.com/a/a", "1.0.0", mod: "A"));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/a/a")], [], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/a/a@1.0.0"], Names(result));
  }

  [Fact]
  public async Task Solve_InstalledModOfSameModName_BlocksCandidate() {
    // Arrange
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/a/a", "2.0.0", mod: "Taken"));
    resolver.Add(Package("github.com/a/a", "1.0.0", mod: "A"));
    Candidate installed = Package("github.com/other/other", "1.0.0", mod: "taken");
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/a/a")], [installed], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/a/a@1.0.0", "github.com/other/other@1.0.0"], Names(result));
  }

  [Fact]
  public async Task Solve_InstalledModsOfSameModName_Throws() {
    // Arrange
    Candidate a = Package("github.com/a/a", "1.0.0", mod: "Same");
    Candidate b = Package("github.com/b/b", "1.0.0", mod: "same");
    GraphSolver solver = new(new FakeResolver());

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph([], [a, b], s_environment));

    // Assert
    Assert.Contains("are mods of the same mod name", exception.Message);
  }

  [Fact]
  public async Task Solve_InstalledPackagesOfSameIdentity_Throws() {
    // Arrange
    Candidate a = Package("github.com/a/a", "1.0.0");
    Candidate b = Package("github.com/A/a", "2.0.0");
    GraphSolver solver = new(new FakeResolver());

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph([], [a, b], s_environment));

    // Assert
    Assert.Contains("are versions of the same package", exception.Message);
  }

  // Installed packages

  [Fact]
  public async Task Solve_InstalledWithSameIdentity_BlocksRequest() {
    // Arrange
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/x/x", ["2.0.0"]);
    Candidate installed = Package("github.com/X/x", "1.0.0");
    GraphSolver solver = new(resolver);

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph(
            [Request("github.com/x/x")], [installed], s_environment));

    // Assert
    Assert.Contains("You requested github.com/x/x, but github.com/X/x 1.0.0 is installed.",
        exception.Message);
  }

  [Fact]
  public async Task Solve_InstalledSamePackage_SatisfiesRequestAndInstalledDependencies() {
    // Arrange
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/x/x", ["2.0.0", "1.0.0"]);
    resolver.AddVersions("github.com/dep/dep", ["1.0.0"]);
    Candidate installedX = Package("github.com/x/x", "1.0.0");
    Candidate installedP = Package("github.com/p/p", "1.0.0",
        dependencies: [Dependency("github.com/dep/dep")]);
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/x/x")], [installedX, installedP], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/dep/dep@1.0.0", "github.com/p/p@1.0.0", "github.com/x/x@1.0.0"],
        Names(result));
    Assert.Same(installedX, result[2]);
  }

  [Fact]
  public async Task Solve_Preferred_IsTriedFirstWhereItFits() {
    // Arrange: a needs d >=1 and e >=1; b needs e ^2. d 1.0.0 and e 1.0.0 are preferred.
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/d/d", ["2.0.0", "1.0.0"]);
    resolver.AddVersions("github.com/e/e", ["2.0.0", "1.0.0"]);
    resolver.Add(Package("github.com/a/a", "1.0.0", dependencies: [
      Dependency("github.com/d/d", ">=1.0.0"), Dependency("github.com/e/e", ">=1.0.0"),
    ]));
    resolver.Add(Package("github.com/b/b", "1.0.0",
        dependencies: [Dependency("github.com/e/e", "^2.0.0")]));
    Candidate preferredD = Package("github.com/d/d", "1.0.0");
    Candidate preferredE = Package("github.com/e/e", "1.0.0");
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/a/a"), Request("github.com/b/b")],
        [],
        s_environment,
        [preferredE, preferredD])).Order;

    // Assert: d keeps its version; e cannot.
    Assert.Equal(
        ["github.com/d/d@1.0.0", "github.com/e/e@2.0.0", "github.com/a/a@1.0.0",
          "github.com/b/b@1.0.0"],
        Names(result));
    Assert.Same(preferredD, result[0]);
  }

  [Fact]
  public async Task RequestCandidate_SamePackage_ReturnsTheCandidateOfTheRequest() {
    // Arrange
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/x/x", ["2.0.0", "1.0.0"]);
    Candidate installed = Package("github.com/x/x", "1.0.0");
    Candidate ofRef = Package("github.com/x/x", "1.0.0", source: "github.com/x/x@branch:main");
    GraphSolver solver = new(resolver);

    // Act & Assert
    Assert.Equal("github.com/x/x", (await solver.RequestCandidate(
        Request("github.com/x/x"), installed, s_environment))?.Source.ToString());
    Assert.Same(ofRef, await solver.RequestCandidate(
        Request("github.com/x/x"), ofRef, s_environment));
    Assert.Null(await solver.RequestCandidate(
        new(Ref.Parse("github.com/x/x", allowFile: false), VersionRange.Parse(">=2.0.0")),
        installed,
        s_environment));
  }

  [Fact]
  public async Task Solve_SamePackageSatisfiesSeveralDependencies_AddsItOnce() {
    // Arrange
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/a/a", "1.0.0",
        dependencies: [Dependency(LeviLamina), Dependency(LeviLamina.ToLowerInvariant())]));
    resolver.AddVersions(LeviLamina, ["1.0.0"]);
    resolver.Add(Package(LeviLamina, "1.0.0", source: LeviLamina.ToLowerInvariant()));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/a/a"), Request(LeviLamina)], [], s_environment)).Order;

    // Assert
    Assert.Equal([$"{LeviLamina}@1.0.0", "github.com/a/a@1.0.0"], Names(result));
  }

  // Refs: stand-in (prot/lip-workspace.7.scd, "Valid states")

  [Fact]
  public async Task Solve_DependencyWithoutRefBeforeRef_PackageOfRefSatisfiesBoth() {
    // Arrange: A requires S (any version) and B; B requires S at branch main. The package at
    // the branch stands in for the versions of S, so it satisfies both.
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/s/s", ["2.0.0", "1.0.0"]);
    resolver.Add(Package("github.com/s/s", "2.5.0", source: "github.com/s/s@branch:main"));
    resolver.Add(Package("github.com/a/a", "1.0.0",
        dependencies: [Dependency("github.com/s/s"), Dependency("github.com/b/b")]));
    resolver.Add(Package("github.com/b/b", "1.0.0",
        dependencies: [Dependency("github.com/s/s@branch:main")]));
    GraphSolver solver = new(resolver);

    // Act
    SolvedGraph graph = await solver.SolveGraph(
        [Request("github.com/a/a")], [], s_environment);

    // Assert
    Assert.Equal(["github.com/s/s@2.5.0", "github.com/b/b@1.0.0", "github.com/a/a@1.0.0"],
        Names(graph.Order));
    Assert.Equal(new[] { 0, 1 }, graph.Dependencies[2].Order());
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Solve_RequestsWithAndWithoutRef_PackageOfRefStandsIn(bool refFirst) {
    // Arrange
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/s/s", ["2.0.0", "1.0.0"]);
    resolver.Add(Package("github.com/s/s", "2.5.0", source: "github.com/s/s@rev:"
        + new string('a', 40)));
    PackageRequest pinned = Request($"github.com/s/s@rev:{new string('a', 40)}");
    PackageRequest plain = Request("github.com/s/s");
    GraphSolver solver = new(resolver);

    // Act
    SolvedGraph graph = await solver.SolveGraph(
        refFirst ? [pinned, plain] : [plain, pinned], [], s_environment);

    // Assert
    Assert.Equal(["github.com/s/s@2.5.0"], Names(graph.Order));
    Assert.Equal([0, 0], graph.RequestSatisfiers);
  }

  [Fact]
  public async Task Solve_DependencyWithoutRefOutsideVersionOfRef_Fails() {
    // Arrange: as above, but A needs S below 2.0.0, which the package at the branch is not.
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/s/s", ["2.0.0", "1.0.0"]);
    resolver.Add(Package("github.com/s/s", "2.5.0", source: "github.com/s/s@branch:main"));
    resolver.Add(Package("github.com/a/a", "1.0.0",
        dependencies: [Dependency("github.com/s/s", "<2.0.0"), Dependency("github.com/b/b")]));
    resolver.Add(Package("github.com/b/b", "1.0.0",
        dependencies: [Dependency("github.com/s/s@branch:main")]));
    GraphSolver solver = new(resolver);

    // Act & Assert
    await Assert.ThrowsAsync<DependencyResolutionException>(() => solver.SolveGraph(
        [Request("github.com/a/a")], [], s_environment));
  }

  [Fact]
  public async Task Solve_TwoRefsOfSameRepository_DoNotStandInForEachOther() {
    // Arrange: a source with a ref is satisfied only by its own candidates.
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/s/s", "2.5.0", source: "github.com/s/s@branch:main"));
    resolver.Add(Package("github.com/s/s", "1.0.0", source: "github.com/s/s@1.0.0"));
    GraphSolver solver = new(resolver);

    // Act & Assert
    await Assert.ThrowsAsync<DependencyResolutionException>(() => solver.SolveGraph(
        [Request("github.com/s/s@branch:main"), Request("github.com/s/s@1.0.0")],
        [],
        s_environment));
  }

  [Fact]
  public async Task Solve_PackageOfRef_DoesNotStandInForOtherVariant() {
    // Arrange
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/s/s", "2.5.0", source: "github.com/s/s@branch:main"));
    resolver.Add(Package("github.com/s/s", "2.0.0", variant: "lua"));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/s/s@branch:main"), Request("github.com/s/s#lua")],
        [],
        s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/s/s@2.5.0", "github.com/s/s#lua@2.0.0"], Names(result));
  }

  [Fact]
  public async Task Solve_InstalledPackageOfRef_DoesNotStandInForClientVariant() {
    // Arrange
    FakeResolver resolver = new();
    resolver.Add(Package("github.com/t/t", "1.0.0", variant: "client"));
    resolver.Add(Package("github.com/r/r", "1.0.0",
        dependencies: [Dependency("github.com/t/t#client")]));
    Candidate installed = Package("github.com/t/t", "2.5.0", source: "github.com/t/t@branch:main");
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/r/r")], [installed], s_environment)).Order;

    // Assert
    Assert.Equal(["github.com/t/t@2.5.0", "github.com/t/t#client@1.0.0", "github.com/r/r@1.0.0"],
        Names(result));
  }

  [Theory]
  [InlineData("1.0.0")]
  [InlineData("")]
  public async Task Solve_InstalledPackageOfRefWithoutVersionInRange_DoesNotStandIn(
      string tag) {
    // Arrange: the package at the branch is in the range of A's dependency, but no version tag
    // of the repository (if any) is, so there is no candidate for it to stand in for.
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/x/b", tag == "" ? [] : [tag]);
    resolver.Add(Package("github.com/a/a", "1.0.0",
        dependencies: [Dependency("github.com/x/b", ">=1.1.0")]));
    Candidate installed = Package("github.com/x/b", "1.2.0", source: "github.com/x/b@branch:main");
    GraphSolver solver = new(resolver);

    // Act & Assert
    await Assert.ThrowsAsync<DependencyResolutionException>(() => solver.SolveGraph(
        [Request("github.com/a/a")], [installed], s_environment));
    await Assert.ThrowsAsync<DependencyResolutionException>(() => solver.SolveGraph(
        [Request("github.com/a/a")], [], s_environment, [installed]));
  }

  [Fact]
  public async Task Solve_InstalledPackageOfRefWithVersionInRange_StandsIn() {
    // Arrange: a version of the repository is in the range, so the package at the branch
    // stands in for it.
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/x/b", ["1.1.0", "1.0.0"]);
    resolver.Add(Package("github.com/a/a", "1.0.0",
        dependencies: [Dependency("github.com/x/b", ">=1.1.0")]));
    Candidate installed = Package("github.com/x/b", "1.2.0", source: "github.com/x/b@branch:main");
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> kept = (await solver.SolveGraph(
        [Request("github.com/a/a")], [installed], s_environment)).Order;
    IReadOnlyList<Candidate> preferred = (await solver.SolveGraph(
        [Request("github.com/a/a")], [], s_environment, [installed])).Order;

    // Assert
    Assert.Same(installed, kept[0]);
    Assert.Same(installed, preferred[0]);
  }

  [Theory]
  [InlineData("1.0.0", false)]
  [InlineData("", false)]
  [InlineData("1.1.0", true)]
  public async Task RequestCandidate_PackageOfRef_StandsInOnlyWithVersionInRange(
      string tag, bool standsIn) {
    // Arrange
    FakeResolver resolver = new();
    resolver.AddVersions("github.com/x/b", tag == "" ? [] : [tag]);
    Candidate ofRef = Package("github.com/x/b", "1.2.0", source: "github.com/x/b@branch:main");
    GraphSolver solver = new(resolver);

    // Act
    Candidate? satisfier = await solver.RequestCandidate(
        new(Ref.Parse("github.com/x/b", allowFile: false), VersionRange.Parse(">=1.1.0")),
        ofRef,
        s_environment);

    // Assert
    Assert.Equal(standsIn ? ofRef : null, satisfier);
  }

  // Failures

  [Fact]
  public async Task Solve_Unsatisfiable_ThrowsWithFailingDependency() {
    // Arrange
    FakeResolver resolver = new();
    resolver.AddVersions(LeviLamina, ["1.2.0", "1.1.0"]);
    resolver.Add(Package("github.com/mods/mod", "1.0.0",
        dependencies: [Dependency(LeviLamina, ">=99.0.0")]));
    GraphSolver solver = new(resolver);

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph(
            [Request("github.com/mods/mod")], [], s_environment));

    // Assert
    Assert.Contains("github.com/mods/mod 1.0.0 needs LeviLamina >=99.0.0, but no version of it"
        + " is available", exception.Message);
  }

  [Fact]
  public async Task Solve_ManyPackagesAndVersions_CompletesQuickly() {
    // Arrange: 50 packages with 100 versions each; every version depends on the next two
    // packages with a range excluding their newest 10 versions.
    FakeResolver resolver = new();
    for (int i = 0; i < 50; i++) {
      string spec = $"github.com/p/p{i}";
      for (int v = 99; v >= 0; v--) {
        List<PackageDependency> dependencies = [];
        for (int j = i + 1; j <= Math.Min(i + 2, 49); j++) {
          dependencies.Add(Dependency($"github.com/p/p{j}", "<90.0.0"));
        }

        resolver.Add(Package(spec, $"{v}.0.0", dependencies: dependencies));
      }
    }

    GraphSolver solver = new(resolver);
    Stopwatch stopwatch = Stopwatch.StartNew();

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/p/p0")], [], s_environment)).Order;

    // Assert
    stopwatch.Stop();
    Assert.Equal(50, result.Count);
    Assert.Equal("github.com/p/p49@89.0.0", Names(result)[0]);
    Assert.Equal("github.com/p/p0@99.0.0", Names(result)[^1]);
    Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"took {stopwatch.Elapsed}");
  }

  [Fact]
  public async Task Solve_DeepUnsatisfiableChain_FailsQuickly() {
    // Arrange: 50 packages × 100 versions in a chain; the last one needs a missing package.
    // Naive backtracking would try 100^49 combinations.
    FakeResolver resolver = new();
    for (int i = 0; i < 50; i++) {
      string spec = $"github.com/p/p{i}";
      for (int v = 99; v >= 0; v--) {
        PackageDependency dependency = Dependency(
            i == 49 ? "github.com/missing/missing" : $"github.com/p/p{i + 1}");
        resolver.Add(Package(spec, $"{v}.0.0", dependencies: [dependency]));
      }
    }

    GraphSolver solver = new(resolver);
    Stopwatch stopwatch = Stopwatch.StartNew();

    // Act
    DependencyResolutionException exception = await Assert.ThrowsAsync<
        DependencyResolutionException>(() => solver.SolveGraph(
            [Request("github.com/p/p0")], [], s_environment));

    // Assert
    stopwatch.Stop();
    Assert.Contains("  - github.com/p/p49 99.0.0", exception.Message);
    Assert.Contains("github.com/missing/missing *, but no version of it is available",
        exception.Message);
    // Far above what a slow machine takes, and far below what trying the combinations would.
    Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"took {stopwatch.Elapsed}");
  }

  [Fact]
  public async Task Solve_LongDependencyChain_DoesNotOverflowStack() {
    // Arrange
    const int length = 5000;
    FakeResolver resolver = new();
    for (int i = 0; i < length; i++) {
      resolver.Add(Package($"github.com/c/c{i}", "1.0.0",
          dependencies: i + 1 < length ? [Dependency($"github.com/c/c{i + 1}")] : []));
    }

    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("github.com/c/c0")], [], s_environment)).Order;
    // The solver returns on a stack that the members it went back through have filled, and
    // the test runner would go on with the tests after this one on it: they start anew.
    await Task.Yield();

    // Assert
    Assert.Equal(length, result.Count);
    Assert.Equal($"github.com/c/c{length - 1}@1.0.0", Names(result)[0]);
    Assert.Equal("github.com/c/c0@1.0.0", Names(result)[^1]);
  }

  // Installation order (prot/lip-workspace.7.scd, "Operations")

  [Fact]
  public async Task Solve_DependencyCycle_OrdersCycleByLowercaseIdentity() {
    // Arrange: Zed -> beta <-> Alpha -> Base.
    FakeResolver resolver = new();
    resolver.Add(Package("example.com/Zed", "1.0.0", dependencies: [Dependency("example.com/beta")]));
    resolver.Add(Package("example.com/beta", "1.0.0",
        dependencies: [Dependency("example.com/Alpha")]));
    resolver.Add(Package("example.com/Alpha", "1.0.0",
        dependencies: [Dependency("example.com/beta"), Dependency("example.com/Base")]));
    resolver.Add(Package("example.com/Base", "1.0.0"));
    GraphSolver solver = new(resolver);

    // Act
    IReadOnlyList<Candidate> result = (await solver.SolveGraph(
        [Request("example.com/Zed")], [], s_environment)).Order;

    // Assert
    Assert.Equal(["example.com/Base@1.0.0", "example.com/Alpha@1.0.0", "example.com/beta@1.0.0",
        "example.com/Zed@1.0.0"], Names(result));
  }

  [Fact]
  public void InstallOrder_Cycle_OrdersByLowercaseIdentityNotOrdinal() {
    // Arrange: ordinal order would put "B" before "a"; '#' sorts before letters.
    Candidate b = Package("example.com/B", "1.0.0");
    Candidate a = Package("example.com/a", "1.0.0");
    Candidate variant = Package("example.com/a", "1.0.0", variant: "x");

    // Act
    IReadOnlyList<Candidate> order = GraphSolver.InstallOrder(
        [b, variant, a], c => c == a ? [b, variant] : c == b ? [variant] : [a]);

    // Assert
    Assert.Equal(["example.com/a@1.0.0", "example.com/a#x@1.0.0", "example.com/B@1.0.0"],
        Names(order));
  }

  [Fact]
  public void InstallOrder_DisconnectedPackages_OrdersByLowercaseIdentity() {
    // Arrange
    Candidate b = Package("example.com/b", "1.0.0");
    Candidate a = Package("example.com/A", "1.0.0");
    Candidate c = Package("example.com/C", "1.0.0");

    // Act
    IReadOnlyList<Candidate> order = GraphSolver.InstallOrder([c, b, a], _ => []);

    // Assert
    Assert.Equal(["example.com/A@1.0.0", "example.com/b@1.0.0", "example.com/C@1.0.0"],
        Names(order));
  }

  [Fact]
  public void InstallOrder_DependencyOutsideSet_IsIgnored() {
    // Arrange
    Candidate a = Package("example.com/a", "1.0.0");
    Candidate outside = Package("example.com/z", "1.0.0");
    Candidate b = Package("example.com/b", "1.0.0");

    // Act
    IReadOnlyList<Candidate> order = GraphSolver.InstallOrder(
        [b, a], c => c == a ? [b, outside] : []);

    // Assert
    Assert.Equal(["example.com/b@1.0.0", "example.com/a@1.0.0"], Names(order));
  }

  private static string[] Names(IEnumerable<Candidate> candidates) =>
      [.. candidates.Select(c => $"{c.Package.Identity}@{c.Package.Version}")];

  private static PackageRequest Request(string source) =>
      new(Ref.Parse(source, allowFile: false), null);

  private static PackageDependency Dependency(string source, string range = "*") =>
      new(Ref.Parse(source, allowFile: false), VersionRange.Parse(range));

  private static Candidate Package(
      string id,
      string version,
      string? source = null,
      string variant = "",
      IReadOnlyList<PackageDependency>? dependencies = null,
      string? mod = null,
      byte[]? mcmod = null,
      bool unavailable = false,
      List<string>? downloads = null) =>
      TestCandidates.Make(id, version, source, variant, dependencies,
          mod is null ? mcmod : WorkspaceHarness.Mcmod(mod), unavailable, downloads);

  private sealed record ResolveCall(string Ref, string? Range);

  /// Maps a source, as written, to its candidates in order, and filters them by range like the
  /// real resolver.
  /// A resolver that records what it is asked to read ahead, and its scopes.
  private sealed class SpeculatingResolver(IResolver inner) : IResolver, ISpeculativeResolver {
    public List<string> Prefetched { get; } = [];

    public int Scopes { get; private set; }

    public bool InScope { get; private set; }

    public IDisposable BeginSpeculation() {
      Scopes++;
      InScope = true;
      return new Scope(this);
    }

    public void Prefetch(Ref source, IVersionConstraint? range, LipEnvironment environment) {
      Assert.True(InScope);
      Prefetched.Add(source.ToString());
    }

    public IAsyncEnumerable<Candidate> ResolveLazy(
        Ref source,
        IVersionConstraint? range,
        LipEnvironment environment,
        Action<string>? onDiagnostic = null) =>
        inner.ResolveLazy(source, range, environment, onDiagnostic);

    private sealed class Scope(SpeculatingResolver resolver) : IDisposable {
      public void Dispose() => resolver.InScope = false;
    }
  }

  private sealed class FakeResolver : IResolver {
    private readonly Dictionary<string, List<Candidate>> _candidates = [];

    public List<ResolveCall> Calls { get; } = [];

    /// Adds a candidate of its source.
    public void Add(Candidate candidate) {
      string key = candidate.Source.ToString();
      if (!_candidates.TryGetValue(key, out List<Candidate>? list)) {
        list = [];
        _candidates[key] = list;
      }

      list.Add(candidate);
    }

    public void AddVersions(string spec, IEnumerable<string> versions) {
      foreach (string version in versions) {
        Add(Package(spec, version));
      }
    }

    public async IAsyncEnumerable<Candidate> ResolveLazy(
        Ref source,
        IVersionConstraint? range,
        LipEnvironment environment,
        Action<string>? onDiagnostic = null) {
      Calls.Add(new ResolveCall(source.ToString(), range?.ToString()));
      await Task.CompletedTask;
      foreach (Candidate candidate in _candidates.GetValueOrDefault(source.ToString(), [])) {
        if (range is null || range.IsSatisfiedBy(candidate.Package.Version)) {
          yield return candidate;
        }
      }
    }
  }
}

/// Candidates for solver tests: a package with one entry for TestCandidates.Environment.
internal static class TestCandidates {
  public static readonly LipEnvironment Environment = new(McmodSide.Server, "win-x64");

  /// The JSON of every entry, which the solver never reads.
  private static readonly JsonElement s_emptyEntry = JsonDocument.Parse("{}").RootElement.Clone();

  /// The provider of packages without assets, which is never asked for one.
  private static readonly IArchiveProvider s_noAssets =
      new Mock<IArchiveProvider>(MockBehavior.Strict).Object;

  /// The files of every archive, which the solver never reads.
  private static readonly Lip.Sdk.Sources.ISource s_archiveSource =
      Mock.Of<Lip.Sdk.Sources.ISource>(MockBehavior.Strict);

  /// A candidate of the package id[#variant]@version resolved for source (by default the
  /// package id with the variant), in the git archive of a commit named after its source and
  /// version. With mcmod, the package is a mod whose asset of type "mcmod" has those bytes; it
  /// is downloaded (recorded in downloads) when first opened, or fails to be when unavailable.
  public static Candidate Make(
      string id,
      string version,
      string? source = null,
      string variant = "",
      IReadOnlyList<PackageDependency>? dependencies = null,
      byte[]? mcmod = null,
      bool unavailable = false,
      List<string>? downloads = null) {
    Ref reference = Ref.Parse(
        source ?? (variant == "" ? id : $"{id}#{variant}"), allowFile: false);
    string key = $"{reference}@{version}";
    string url = $"https://example.com/{id}/{version}.mcmod";
    List<EntryAsset> assets = mcmod is null ? [] : [new EntryAsset(AssetType.Mcmod, [url], [])];
    PackageEntry entry = new() {
      Side = Environment.Side,
      Platform = Environment.Platform,
      Dependencies = dependencies ?? [],
      Assets = assets,
      Json = s_emptyEntry,
    };

    Package package = new(id, variant, SemVersion.Parse(version), entry) {
      Manifest = Manifest(id, version, variant, entry),
    };
    if (mcmod is null) {
      return Candidate.Create(
          package,
          Archive(key, reference),
          reference,
          s_noAssets);
    }

    Mock<IArchiveProvider> provider = new();
    provider
        .Setup(p => p.OpenAsset(It.IsAny<IReadOnlyList<string>>()))
        .Returns((IReadOnlyList<string> urls) => {
          downloads?.Add(urls[0]);
          return unavailable
              ? throw new ArchiveUnavailableException($"404 {urls[0]}")
              : Task.FromResult<Lip.Sdk.Sources.ISource>(new ZipSource(mcmod!));
        });

    return Candidate.Create(
        package,
        Archive(key, reference),
        reference,
        provider.Object);
  }

  /// The package file of a package with just one entry.
  public static JsonElement Manifest(
      string id, string version, string variant, PackageEntry entry) =>
      JsonSerializer.SerializeToElement(new JsonObject {
        [PackageFormat.FormatKey] = PackageFormat.Format,
        ["id"] = id,
        ["version"] = version,
        ["variants"] = new JsonObject {
          [variant] = new JsonArray(JsonNode.Parse(entry.Json.GetRawText())),
        },
      });

  /// The git archive of a candidate, of a commit named after its key (ignoring ASCII case).
  private static ArchiveHandle Archive(string key, Ref reference) => new(
      key,
      s_archiveSource,
      Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(PackageNames.Fold(key)))));
}
