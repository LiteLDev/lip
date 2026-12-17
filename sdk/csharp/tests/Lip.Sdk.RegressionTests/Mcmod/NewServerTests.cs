using Lip.Sdk.Catalog;
using Lip.Sdk.Config;
using Lip.Sdk.Host;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Versions;
using Semver;
using GameVersion = Lip.Sdk.Versions.GameVersion;

namespace Lip.Sdk.RegressionTests.Mcmod;

/// What the interface reads from the network for a new server and for the reachability of GitHub
/// (prot/lip-tui.1.scd, "Server setup", "GitHub reachability"), against the real services.
public class NewServerTests(ITestOutputHelper output) {
  [Fact]
  public async Task BuildsList_NamesReleaseVersionsWithWindowsBuilds() {
    BedrockServer server = BedrockServer.Parse(await BedrockServer.Download());
    List<SemVersion> releases = [.. server.ReleaseVersions];

    Assert.NotEmpty(releases);
    Assert.True(server.HasBuild(GameBuild.Windows, releases[0]));
    Assert.Contains(releases, v => server.HasBuild(GameBuild.Linux, v));
    output.WriteLine($"{releases.Count} release versions, newest {releases[0]}");
  }

  [Fact]
  public async Task LoaderVersions_OfARecentGame_NameLeviLamina() {
    HostServices host = new(Lip.Sdk.Tests.TestEnvironment.Instance);
    CatalogClient client = Catalog.Catalog.Open(new CatalogOptions("server", "win-x64"), host);
    IReadOnlyList<GameVersion> games = await client.GameVersionsAsync(
        "server", "win-x64", TestContext.Current.CancellationToken);
    Detail detail = await client.DetailAsync(
        GameSetup.LoaderRepository, TestContext.Current.CancellationToken);
    LoaderSupport support = new(Catalog.Catalog.ToInternal(detail));
    long started = Environment.TickCount64;

    IReadOnlyList<string> loaders = [];
    foreach (GameVersion game in games.Take(10)) {
      loaders = support.VersionsFor(SemVersion.Parse(game.Release, SemVersionStyles.Strict));
      if (loaders.Count > 0) {
        output.WriteLine($"Game {game.Release}: LeviLamina {string.Join(", ", loaders)}, after"
            + $" {Environment.TickCount64 - started} ms");
        break;
      }
    }

    Assert.NotEmpty(loaders);
  }

  [Fact]
  public async Task GithubProbe_ReachesGithubDirectly() {
    HostServices host = new(Lip.Sdk.Tests.TestEnvironment.Instance);
    long started = Environment.TickCount64;

    bool ok = await Config.Config.ProbeAsync("", host, TestContext.Current.CancellationToken);

    output.WriteLine($"{(ok ? "reached" : "failed")} after {Environment.TickCount64 - started} ms");
    Assert.True(ok);
  }
}
