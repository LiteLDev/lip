using Lip.Sdk.Host;
using Lip.Sdk.Mcmod;
using Semver;

namespace Lip.Sdk.RegressionTests.Mcmod;

/// What the SDK reads from the network for a new server and for the reachability of GitHub
/// (protocol/lip-setup.1.scd; protocol/lip-tui.1.scd, "GitHub reachability"), against the real services.
public class NewServerTests(ITestOutputHelper output) {
  [Fact]
  public async Task BuildsList_NamesReleaseVersionsWithWindowsBuilds() {
    HostEnvironment.Use(Lip.Sdk.Tests.TestEnvironment.Instance);
    BedrockServer server = BedrockServer.Parse(await BedrockServer.Download());
    List<SemVersion> releases = [.. server.ReleaseVersions];

    Assert.NotEmpty(releases);
    Assert.True(server.HasBuild(GameBuild.Windows, releases[0]));
    Assert.Contains(releases, v => server.HasBuild(GameBuild.Linux, v));
    output.WriteLine($"{releases.Count} release versions, newest {releases[0]}");
  }

  [Fact]
  public async Task LoaderVersions_OfARecentGame_NameLeviLamina() {
    HostEnvironment.Use(Lip.Sdk.Tests.TestEnvironment.Instance);
    BedrockServer server = BedrockServer.Parse(await BedrockServer.Download());
    LoaderSupport support = await LoaderSupport.ReadAsync(
        cancellationToken: TestContext.Current.CancellationToken);
    long started = Environment.TickCount64;

    IReadOnlyList<string> loaders = [];
    foreach (SemVersion game in server.ReleaseVersions.Take(10)) {
      loaders = support.VersionsFor(game);
      if (loaders.Count > 0) {
        output.WriteLine($"Game {game}: LeviLamina {string.Join(", ", loaders)}, after"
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
