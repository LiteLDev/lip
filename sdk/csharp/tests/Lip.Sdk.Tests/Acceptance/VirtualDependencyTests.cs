using System.Text.Json;
using Lip.Sdk.Mcmod;

namespace Lip.Sdk.Tests.Acceptance;

/// The virtual dependencies (D3′ of the SDK alignment; prot/lip-package.7.scd, "Dependency
/// kinds"): github.com/LiteLDev/minecraft[#v], the game of the workspace, v being its build
/// ("", windows or linux), and its legacy alias github.com/LiteLDev/bds[#v], read as
/// minecraft[#v]. Both are satisfied by the game that the workspace has, and neither repository
/// is ever read (D5′): no request names it, directly or through a proxy.
public sealed class VirtualDependencyTests : IDisposable {
  private const string PendingU4 =
      "pending #550: the engine reads github.com/LiteLDev/minecraft as the game of the workspace"
      + " (D3′); on main the resolver rejects it as the client game";

  private const string PendingU4Hint =
      "pending #550: bds#<build> is read as minecraft#<build> (D3′); on main bds#windows is a"
      + " package variant of the server";

  private const string Game = "1.21.0";

  private readonly RecordingNetwork _net = new();
  private readonly AcceptanceWorkspace _ws = new();

  public VirtualDependencyTests() {
    _net.ServeServerBuilds(File.ReadAllText(Conformance.PathOf("server", "bds-versions.json")));
    _ws.AddGame(Game);
  }

  public void Dispose() => _net.Dispose();

  private void AssertNoGameRepositoryContacted() {
    foreach (string repository in RecordingNetwork.GameRepositories) {
      Assert.False(
          _net.Contacted(repository),
          $"{repository} was contacted:\n{string.Join("\n", _net.Requests)}");
    }
  }

  /// Installs, as a dry run, a package that depends on the key with the range; returns what the
  /// SDK told the user, with the package directory (a name that no message has otherwise) named
  /// "pkg" whatever it was.
  private async Task<IReadOnlyList<string>> PlanPackageNeeding(
      string key, string range, string directory = "pkg") {
    string package = _ws.AddPackage(
        directory,
        "example.com/needs-game",
        JsonSerializer.Serialize(new Dictionary<string, string> { [key] = range }));
    int from = _ws.Messages.Count;
    OperationResult result = await _ws.Client.Install(
        [package], dryRun: true, cancellationToken: TestContext.Current.CancellationToken);
    Assert.True(result.Changes);
    return [
      .. _ws.Messages.Skip(from)
          .Select(m => m.Replace(directory, "pkg", StringComparison.Ordinal)),
    ];
  }

  [Theory]
  [InlineData("github.com/LiteLDev/bds")]
  [InlineData("bds")]
  public async Task Install_DryRun_DependencyOnBds_IsSatisfiedByTheGameWithoutReadingIt(
      string key) {
    // Act
    await PlanPackageNeeding(key, "1.21.*");

    // Assert
    AssertNoGameRepositoryContacted();
  }

  [Theory(Skip = PendingU4)]
  [InlineData("github.com/LiteLDev/minecraft")]
  [InlineData("minecraft")]
  public async Task Install_DryRun_DependencyOnMinecraft_IsSatisfiedByTheGameWithoutReadingIt(
      string key) {
    // Act
    await PlanPackageNeeding(key, "1.21.*");

    // Assert
    AssertNoGameRepositoryContacted();
  }

  [Theory(Skip = PendingU4Hint)]
  [InlineData("github.com/LiteLDev/bds#windows")]
  [InlineData("bds#windows")]
  public async Task Install_DryRun_DependencyOnBdsWithABuildHint_IsSatisfiedByTheGame(string key) {
    // Act
    await PlanPackageNeeding(key, "1.21.*");

    // Assert
    AssertNoGameRepositoryContacted();
  }

  /// minecraft is canonical and bds a legacy alias of it: a package that depends on either, with
  /// or without the build hint of the workspace's game, needs the same game, so the plans are
  /// the same.
  [Theory(Skip = PendingU4)]
  [InlineData("bds", "1.21.*")]
  [InlineData("github.com/LiteLDev/bds", "1.21.*")]
  [InlineData("bds#windows", "1.21.*")]
  [InlineData("github.com/LiteLDev/bds", ">=1.21.0-patch.3")]
  public async Task Install_DryRun_BdsAndMinecraft_NeedTheSameGame(string alias, string range) {
    // Act
    IReadOnlyList<string> canonical = await PlanPackageNeeding("minecraft", range, "pkg-canonical");
    IReadOnlyList<string> legacy = await PlanPackageNeeding(alias, range, "pkg-legacy");

    // Assert
    Assert.Equal(canonical, legacy);
    AssertNoGameRepositoryContacted();
  }

  /// minecraft#linux is the Linux build of the game, and bds#linux its legacy name.
  [Theory]
  [InlineData("bds#linux")]
  [InlineData("github.com/LiteLDev/bds#linux")]
  public async Task Install_DryRun_DependencyOnBdsLinux_IsSatisfiedByTheLinuxGame(string key) {
    // Arrange
    _ws.AddGame(Game, buildHint: "linux");

    // Act
    await PlanPackageNeeding(key, "1.21.*");

    // Assert
    AssertNoGameRepositoryContacted();
  }

  [Theory(Skip = PendingU4)]
  [InlineData("minecraft#linux")]
  [InlineData("github.com/LiteLDev/minecraft#linux")]
  [InlineData("minecraft#windows")]
  public async Task Install_DryRun_DependencyOnMinecraftOfABuild_IsSatisfiedByTheGameOfIt(
      string key) {
    // Arrange
    _ws.AddGame(Game, buildHint: key.EndsWith("#linux", StringComparison.Ordinal) ? "linux" : "");

    // Act
    await PlanPackageNeeding(key, "1.21.*");

    // Assert
    AssertNoGameRepositoryContacted();
  }

  /// bds#linux gives the plan that minecraft#linux gives.
  [Fact(Skip = PendingU4)]
  public async Task Install_DryRun_BdsLinuxAndMinecraftLinux_NeedTheSameGame() {
    // Arrange
    _ws.AddGame(Game, buildHint: "linux");

    // Act
    IReadOnlyList<string> canonical =
        await PlanPackageNeeding("minecraft#linux", "1.21.*", "pkg-canonical");
    IReadOnlyList<string> legacy = await PlanPackageNeeding("bds#linux", "1.21.*", "pkg-legacy");

    // Assert
    Assert.Equal(canonical, legacy);
    AssertNoGameRepositoryContacted();
  }

  /// The game has no variant but its builds: "", windows and linux.
  [Theory]
  [InlineData("minecraft#client")]
  [InlineData("bds#other")]
  public async Task Install_DryRun_GameOfAnotherVariant_IsNotValid(string key) {
    // Act & Assert
    await Assert.ThrowsAnyAsync<Exception>(() => PlanPackageNeeding(key, "1.21.*"));
    AssertNoGameRepositoryContacted();
  }

  /// The versions of the game come from the builds list (D4), whichever name asks for them, and
  /// never from a repository.
  [Fact]
  public async Task PackageVersions_Bds_AreTheVersionsOfTheBuildsList() {
    // Arrange
    using JsonDocument fixture = Conformance.Json("server", "packages.json");
    string[] expected = [
      .. fixture.RootElement.GetProperty("packages").EnumerateArray()
          .Select(p => p.GetProperty("version").GetString()!),
    ];

    // Act
    IReadOnlyList<Semver.SemVersion> versions =
        await _ws.Client.PackageVersions("github.com/LiteLDev/bds");

    // Assert
    Assert.Equal(
        expected.Order(StringComparer.Ordinal),
        versions.Select(v => v.ToString()).Order(StringComparer.Ordinal));
    Assert.True(_net.Asked(RecordingNetwork.ServerBuilds));
    AssertNoGameRepositoryContacted();
  }

  [Fact(Skip = PendingU4)]
  public async Task PackageVersions_Minecraft_AreThoseOfBds() {
    // Act
    IReadOnlyList<Semver.SemVersion> canonical =
        await _ws.Client.PackageVersions("github.com/LiteLDev/minecraft");
    IReadOnlyList<Semver.SemVersion> legacy =
        await _ws.Client.PackageVersions("github.com/LiteLDev/bds");

    // Assert
    Assert.NotEmpty(canonical);
    Assert.Equal(legacy, canonical);
    AssertNoGameRepositoryContacted();
  }
}
