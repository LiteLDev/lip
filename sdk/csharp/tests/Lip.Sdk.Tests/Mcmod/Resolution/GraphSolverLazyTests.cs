using Lip.Sdk.Internal.Mcmod;
using Lip.Sdk.Internal.Mcmod.Resolution;

namespace Lip.Sdk.Tests.Mcmod.Resolution;

/// GraphSolver consumes candidates lazily (IResolver.ResolveLazy), so that a remote repository
/// with many version tags only opens the tags the search reaches.
public class GraphSolverLazyTests {
  private const string Base = "github.com/base/base";

  private static readonly LipEnvironment s_environment = TestCandidates.Environment;

  [Fact]
  public async Task Solve_RequestWithManyVersions_ProducesOnlyTheFirstCandidate() {
    // Arrange
    CountingResolver resolver = new();
    resolver.Add(Base, 300);

    // Act
    IReadOnlyList<Candidate> result = (await new GraphSolver(resolver).SolveGraph(
        [new PackageRequest(Ref.Parse(Base, allowFile: false), null)], [], s_environment)).Order;

    // Assert
    Assert.Equal("299.0.0", Assert.Single(result).Package.Version.ToString());
    Assert.Equal(1, resolver.Produced);
  }

  [Fact]
  public async Task Solve_DependencySatisfiedByInstalledMember_DoesNotEnumerateOtherVersions() {
    // Arrange
    CountingResolver resolver = new();
    resolver.Add(Base, 300);
    resolver.Add("github.com/mod/mod", 1,
        dependencies: [
          new PackageDependency(Ref.Parse(Base, allowFile: false), VersionRange.Parse("*")),
        ]);
    Candidate installed = TestCandidates.Make(Base, "5.0.0");

    // Act
    IReadOnlyList<Candidate> result = (await new GraphSolver(resolver).SolveGraph(
        [new PackageRequest(Ref.Parse("github.com/mod/mod", allowFile: false), null)],
        [installed],
        s_environment)).Order;

    // Assert: the dependency is satisfied by the installed Base 5.0.0 without walking 300
    // versions.
    Assert.Equal([$"{Base}@5.0.0", "github.com/mod/mod@0.0.0"],
        result.Select(c => $"{c.Package.Identity}@{c.Package.Version}"));
    Assert.True(resolver.Produced <= 3, $"produced {resolver.Produced} candidates");
  }

  [Fact]
  public async Task Solve_NewestVersionsClash_ProducesCandidatesOnlyUntilOneFits() {
    // Arrange: the five newest versions of Base require github.com/other/other 2.0.0, clashing
    // with the installed 1.0.0; 294.0.0 accepts 1.0.0.
    CountingResolver resolver = new();
    resolver.AddWithDeps(Base, 300, v => v >= 295
        ? [new PackageDependency(Ref.Parse("github.com/other/other", allowFile: false), VersionRange.Parse("2.0.0"))]
        : [new PackageDependency(Ref.Parse("github.com/other/other", allowFile: false), VersionRange.Parse("1.0.0"))]);
    Candidate installed = TestCandidates.Make("github.com/other/other", "1.0.0");
    resolver.Add("github.com/other/other", 3);

    // Act
    IReadOnlyList<Candidate> result = (await new GraphSolver(resolver).SolveGraph(
        [new PackageRequest(Ref.Parse(Base, allowFile: false), null)],
        [installed],
        s_environment)).Order;

    // Assert
    Assert.Contains(result, c => c.Package.Id == Base && c.Package.Version.ToString() == "294.0.0");
    Assert.True(resolver.Produced < 20, $"Expected lazy resolution, produced {resolver.Produced}");
  }

  /// Produces the candidates of a source one by one, counting them.
  private sealed class CountingResolver : IResolver {
    private readonly Dictionary<string, List<Candidate>> _candidates = [];

    public int Produced { get; private set; }

    public void AddWithDeps(
        string spec,
        int count,
        Func<int, IReadOnlyList<PackageDependency>> dependencies) {
      _candidates[spec] = [
        .. Enumerable.Range(0, count).Reverse().Select(i => TestCandidates.Make(
            spec,
            $"{i}.0.0",
            dependencies: dependencies(i))),
      ];
    }

    /// Adds the versions count-1.0.0 down to 0.0.0 of a remote repository; mod names the mod
    /// name of each major version, or null for a file package.
    public void Add(
        string spec,
        int count,
        IReadOnlyList<PackageDependency>? dependencies = null,
        Func<int, string?>? mod = null) {
      _candidates[spec] = [
        .. Enumerable.Range(0, count).Reverse().Select(i => TestCandidates.Make(
            spec,
            $"{i}.0.0",
            dependencies: dependencies,
            mcmod: mod?.Invoke(i) is string name ? WorkspaceHarness.Mcmod(name) : null)),
      ];
    }

    public async IAsyncEnumerable<Candidate> ResolveLazy(
        Ref source,
        IVersionConstraint? range,
        LipEnvironment environment,
        Action<string>? onDiagnostic = null) {
      foreach (Candidate candidate in _candidates.GetValueOrDefault(source.ToString(), [])) {
        if (range is null || range.IsSatisfiedBy(candidate.Package.Version)) {
          Produced++;
          await Task.Yield();
          yield return candidate;
        }
      }
    }
  }
}
