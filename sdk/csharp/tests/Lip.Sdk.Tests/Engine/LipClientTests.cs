using System.Net.Http;

namespace Lip.Sdk.Tests.Engine;

/// One LipClient for any workspace (protocol/lip-sdk.3.scd, "Lip" and "Host").
public sealed class LipClientTests : IDisposable {
  private readonly string _other = Directory.CreateTempSubdirectory("lip-other-").FullName;

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  public void Dispose() => Directory.Delete(_other, recursive: true);

  /// A workspace of git, whose LipClient is used for _other too, which has the same game.
  private ConformanceEngine Workspaces(ParallelFetchTests.FakeGit git) {
    ConformanceEngine ws = new(serveBuilds: true) { Serve = git.Serve };
    ws.WriteState([]);
    Directory.CreateDirectory(Path.Join(_other, ".lip"));
    File.Copy(ws.StatePath, Path.Join(_other, ".lip", "state.json"));
    return ws;
  }

  private static async Task<string[]> Installed(LipClient lip, string workspace) => [
    .. (await lip.PackagesAsync(workspace, Token))
        .Where(p => p.Id.StartsWith("example.com/", StringComparison.Ordinal))
        .Select(p => $"{p.Id}@{p.Version}"),
  ];

  private static string Add(ParallelFetchTests.FakeGit git, string id, string version) {
    git.Add(id, version, new FixturePackage(id, version).Toml("server"));
    return id;
  }

  private static string Repo(string name) =>
      $"example.com/o{Guid.NewGuid().ToString("N")[..12]}/{name}";

  // REQ-SDK-004: the plan of one workspace says nothing to an operation on another.
  [Fact]
  public async Task SeveralWorkspaces_InTurn() {
    ParallelFetchTests.FakeGit git = new();
    string a = Add(git, Repo("a"), "1.0.0");
    string b = Add(git, Repo("b"), "1.0.0");
    using ConformanceEngine ws = Workspaces(git);
    LipClient lip = ws.Engine.Lip;

    Assert.Contains(
        await lip.PlanAsync(ws.Workspace, [a], update: false, Token),
        p => p is { Action: "install", Version: "1.0.0" });
    Add(git, a, "1.1.0");
    await lip.InstallAsync(_other, [a, b], new OperationOptions(), Token);
    await lip.InstallAsync(ws.Workspace, [a], new OperationOptions(), Token);

    string[] others = [$"{a}@1.1.0", $"{b}@1.0.0"];
    Assert.Equal(others.Order(), (await Installed(lip, _other)).Order());
    Assert.Equal(a, Assert.Single(await Installed(lip, ws.Workspace)).Split('@')[0]);
  }

  // REQ-SDK-004: each operation holds the lock of its own workspace while the other is under way.
  [Fact]
  public async Task SeveralWorkspaces_AtTheSameTime() {
    ParallelFetchTests.FakeGit git = new();
    string a = Add(git, Repo("a"), "1.0.0");
    string b = Add(git, Repo("b"), "1.0.0");
    Func<bool> overlapped =
        ParallelFetchTests.Overlap(git, 2, (_, body) => body.Contains("ls-refs"));
    using ConformanceEngine ws = Workspaces(git);
    LipClient lip = ws.Engine.Lip;

    await Task.WhenAll(
        lip.InstallAsync(ws.Workspace, [a], new OperationOptions(), Token),
        lip.InstallAsync(_other, [b], new OperationOptions(), Token));

    Assert.True(overlapped());
    Assert.Equal([$"{a}@1.0.0"], await Installed(lip, ws.Workspace));
    Assert.Equal([$"{b}@1.0.0"], await Installed(lip, _other));
  }

  // INV-SDK-001: only refs that start with a prefix, none without one.
  [Fact]
  public async Task ListRefs_GivesTheRefsOfThePrefixes() {
    ParallelFetchTests.FakeGit git = new();
    string a = Add(git, Repo("a"), "1.0.0");
    Add(git, a, "2.0.0");
    using ConformanceEngine ws = Workspaces(git);
    Uri url = new($"https://{a}.git");

    Assert.Equal(
        ["refs/tags/v2.0.0"], (await ws.Engine.Lip.ListRefsAsync(url, ["refs/tags/v2"], Token)).Keys);
    Assert.Empty(await ws.Engine.Lip.ListRefsAsync(url, [], Token));
  }

  // REQ-SDK-005
  [Fact]
  public void InvalidHost_IsRejected() {
    HostEnvironment environment = TestEnvironment.Instance;
    HostProfile profile = new("server", "win-x64");
    _ = new LipClient(new Host(environment, profile));
    foreach (Host? host in (Host?[])[
        null,
        new Host(null!, profile),
        new Host(environment, null!),
        new Host(environment with { CacheDir = "" }, profile),
        new Host(environment with { Transport = null! }, profile),
        new Host(environment, profile with { Side = "desktop" }),
        new Host(environment, profile with { Side = "" }),
        new Host(environment, profile with { Platform = "" }),
    ]) {
      LipException ex = Assert.Throws<LipException>(() => new LipClient(host!));
      Assert.Equal(ErrorCodes.PkgInvalidArgument, ex.Code);
    }
  }
}
