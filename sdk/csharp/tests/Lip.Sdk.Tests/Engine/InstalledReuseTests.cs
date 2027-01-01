using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Lip.Sdk.Internal.Engine;

namespace Lip.Sdk.Tests.Engine;

// REQ-WKS-002, REQ-WKS-003, REQ-WKS-004, REQ-WKS-005
/// Cases of local reuse, uninstalling and planning beside those of
/// tests/sdk/conformance/engine/uninstall.json (protocol/lip-workspace.7.scd).
public sealed class InstalledReuseTests {
  private const string Lib = "provided.example/lib";
  private const string App = "provided.example/app";
  private const string Other = "provided.example/other";
  private const string Commit = "0123456789012345678901234567890123456789";

  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  private static FixturePackage Pkg(
      string id, string version = "1.0.0", string? dest = null, string variant = "",
      params (string Key, string Range)[] deps) =>
      new(id, version, variant, [.. deps.Select(d => KeyValuePair.Create(d.Key, d.Range))],
          Dest: dest);

  private static JsonObject Overriding(ConformanceEngine ws, JsonObject record, string owner) {
    byte[] saved = "saved"u8.ToArray();
    string backup = Convert.ToHexStringLower(SHA256.HashData(saved));
    ws.WriteFile($".lip/overrides/{backup}", saved);
    record["overrides"] = new JsonArray(new JsonObject {
      ["path"] = (string)record["files"]![0]!,
      ["owner"] = owner,
      ["backup"] = backup,
    });
    return record;
  }

  private static List<(string, string)> Installed(ConformanceEngine ws) => [
    .. ws.ReadState()["packages"]!.AsArray().Select(
        p => (ConformanceEngine.IdentityOf(p!), (string)p!["manifest"]!["version"]!)),
  ];

  // REQ-WKS-002: a new package may override a file of a transitive dependency reused locally.
  [Fact]
  public async Task Install_OverLocallyReusedDependencies_MayOverrideTheirFiles() {
    using ConformanceEngine ws = new(available: [
      Pkg(App, dest: "shared", deps: (Other, "*")),
    ]);
    ws.WriteState([
      ws.Install(Pkg(Lib, dest: "shared"), true, "provided"),
      ws.Install(Pkg(Other, deps: (Lib, "*")), true, "provided"),
    ]);

    await ws.Engine.InstallAsync([App], new OperationOptions(), Ct);

    JsonNode app = ws.ReadState()["packages"]!.AsArray()
        .Single(p => ConformanceEngine.IdentityOf(p!) == App)!;
    Assert.Equal(Lib, (string?)app["overrides"]![0]!["owner"]);
    Assert.DoesNotContain(Lib, ws.Queried);
    Assert.DoesNotContain(Other, ws.Queried);
  }

  // REQ-WKS-002: an overrider reused locally opens its archive when it is installed again.
  [Fact]
  public async Task Update_ReplacedOwner_ReinstallsTheLocallyReusedOverrider() {
    FixturePackage overrider = Pkg(App, dest: "shared", deps: (Lib, "*"));
    using ConformanceEngine ws = new(available: [
      Pkg(Lib, "1.1.0", dest: "shared"),
      overrider,
      Pkg(Other, "1.1.0", deps: [(App, "*"), (Lib, "^1.1.0")]),
    ]);
    ws.WriteState([
      ws.Install(Pkg(Lib, dest: "shared"), false, "provided"),
      Overriding(ws, ws.Install(overrider, false, "provided"), Lib),
      ws.Install(Pkg(Other, deps: (App, "*")), true, "provided"),
    ]);
    ws.WriteFile("shared", "stale");

    await ws.Engine.UpdateAsync([Other], new OperationOptions(), Ct);

    Assert.Contains((Lib, "1.1.0"), Installed(ws));
    Assert.Equal("data", File.ReadAllText(ws.PathOf("shared")));
    JsonNode app = ws.ReadState()["packages"]!.AsArray()
        .Single(p => ConformanceEngine.IdentityOf(p!) == App)!;
    Assert.Equal(Lib, (string?)app["overrides"]![0]!["owner"]);
  }

  // REQ-WKS-002: when keeping the installed package leads to no valid state, the source decides.
  [Fact]
  public async Task Install_LocalChoiceLeadsNowhere_ResolvesFromTheSource() {
    const string Missing = "provided.example/missing";
    using ConformanceEngine ws = new(available: [
      Pkg(Lib, "2.0.0"),
      Pkg(App, deps: (Lib, "*")),
    ]);
    ws.WriteState([ws.Install(Pkg(Lib, deps: (Missing, "*")), false, "provided")]);

    await ws.Engine.InstallAsync([App], new OperationOptions(), Ct);

    Assert.Equal([(Lib, "2.0.0"), (App, "1.0.0")], Installed(ws));
    Assert.Contains(Lib, ws.Queried);
  }

  // REQ-WKS-002: an identity taken by a member that cannot satisfy ends the enumeration.
  [Fact]
  public async Task Install_IdentityTaken_StopsEnumeratingCandidates() {
    using ConformanceEngine ws = new(available: [
      .. Enumerable.Range(0, 20).Select(i => Pkg(Lib, $"2.{19 - i}.0")),
      Pkg(App, deps: (Lib, "^2.0.0")),
    ]);
    ws.WriteState([ws.Install(Pkg(Lib), true, "provided")]);

    LipException error = await Assert.ThrowsAnyAsync<LipException>(
        () => ws.Engine.InstallAsync([App], new OperationOptions(), Ct));

    Assert.Equal(ErrorCodes.PkgUnresolved, error.Code);
    Assert.True(ws.PackageReads <= 3, $"{ws.PackageReads} packages were read.");
  }

  // REQ-WKS-003: an owner that is only removed leaves its overrider in place.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Uninstall_OverriddenOwner_KeepsTheOverriderAndDropsTheOverride(
      bool noDependencies) {
    using ConformanceEngine ws = new();
    ws.WriteState([
      ws.Install(Pkg("example.com/lib", dest: "shared"), true, "git", Commit),
      Overriding(ws, ws.Install(Pkg("example.com/app", dest: "shared"), true, "git", Commit),
          "example.com/lib"),
    ]);

    await ws.Engine.UninstallAsync(
        ["example.com/lib"], new OperationOptions(NoDependencies: noDependencies), Ct);

    JsonNode app = Assert.Single(ws.ReadState()["packages"]!.AsArray())!;
    Assert.Null(app["overrides"]);
    Assert.Equal("shared", (string?)app["files"]![0]);
    Assert.Equal("data", File.ReadAllText(ws.PathOf("shared")));
    Assert.Empty(ws.Requests);
  }

  // REQ-WKS-003, REQ-WKS-004: falling back to resolution still leaves the game alone and keeps
  // what the other recorded dependencies need.
  [Theory]
  [InlineData("1.26.60.6")]
  [InlineData(null)]
  public async Task Uninstall_Fallback_LeavesTheGameAlone(string? game) {
    using ConformanceEngine ws = new(game: game, available: [Pkg(Lib)]);
    ws.WriteState([
      ws.Install(Pkg("example.com/base"), false, "url"),
      ws.Install(Pkg(App, deps: [(Lib, "*"), ("example.com/base", "*"), ("minecraft", "^1.20.0")]),
          true, "provided"),
      ws.Install(Pkg(Other), true, "provided"),
    ]);
    JsonNode? before = ws.ReadState()["game"];

    await ws.Engine.UninstallAsync([Other], new OperationOptions(), Ct);

    Assert.Equal(
        [("example.com/base", "1.0.0"), (App, "1.0.0"), (Lib, "1.0.0")],
        Installed(ws).Order());
    Assert.True(JsonNode.DeepEquals(before, ws.ReadState()["game"]));
    Assert.Empty(ws.Requests);
    Assert.Equal(0, ws.GameCalls);
  }

  // REQ-WKS-003: role variants in an uninstall read an origin only when two packages fit.
  [Theory]
  [InlineData("tooth.json", "example.com/lib", "2.0.0")]
  [InlineData("lip.toml", "example.com/lib#client", "1.0.0")]
  public async Task Uninstall_TwoCandidatesOfARoleVariant_ChoosesByOrigin(
      string origin, string kept, string version) {
    using ConformanceEngine ws = new("client", legacyRoleVariants: true);
    JsonObject app = ws.Install(
        Pkg("example.com/app", deps: ("example.com/lib#client", "*")), true, "git", Commit);
    app["manifest"]!["x-levilauncher-read-from"] = origin;
    JsonObject canonical = ws.Install(Pkg("example.com/lib", "2.0.0"), false, "git", Commit);
    canonical["manifest"]!["x-levilauncher-read-from"] = "lip.toml";
    JsonObject role = ws.Install(
        Pkg("example.com/lib", dest: "role", variant: "client"), false, "git", Commit);
    role["manifest"]!["x-levilauncher-read-from"] = "tooth.json";
    ws.WriteState([canonical, role, app, ws.Install(Pkg(Other), true, "provided")]);

    await ws.Engine.UninstallAsync([Other], new OperationOptions(), Ct);

    Assert.Equal([(kept, version), ("example.com/app", "1.0.0")], Installed(ws));
    Assert.Empty(ws.Requests);
  }

  // REQ-WKS-003: neither removed packages nor the only candidate have their origin read.
  [Fact]
  public async Task Uninstall_RoleVariants_ReadsNoNeedlessOrigin() {
    using ConformanceEngine ws = new("client", legacyRoleVariants: true);
    ws.WriteState([
      ws.Install(Pkg("example.com/lib"), false, "git", Commit),
      ws.Install(Pkg("example.com/app", deps: ("example.com/lib#client", "*")), true, "git",
          Commit),
      ws.Install(Pkg("example.com/gone", variant: "client", deps: ("example.com/x#client", "*")),
          true, "git", Commit),
    ]);

    await ws.Engine.UninstallAsync(["example.com/gone#client"], new OperationOptions(), Ct);

    Assert.Equal([("example.com/lib", "1.0.0"), ("example.com/app", "1.0.0")], Installed(ws));
    Assert.Empty(ws.Requests);
  }

  // REQ-WKS-002: installing beside role variants whose origin decides nothing reads none.
  [Fact]
  public async Task Install_UnrelatedRoleVariants_ReadsNoOrigin() {
    using ConformanceEngine ws = new("client", legacyRoleVariants: true, available: [Pkg(App)]);
    ws.WriteState([
      ws.Install(Pkg("levimc.internal/mcpack/base", variant: "client"), true, "store"),
      ws.Install(Pkg("example.com/lib", variant: "client"), true, "git", Commit),
    ]);

    await ws.Engine.InstallAsync([App], new OperationOptions(), Ct);

    Assert.Equal(3, Installed(ws).Count);
    Assert.Empty(ws.Requests);
  }

  // REQ-WKS-002: a setup reuses an installed dependency that fits the game it chooses.
  [Theory]
  [InlineData("1.26.60.6", "minecraft")]
  [InlineData("1.26.70.3", "minecraft")]
  [InlineData("1.26.70.3", "github.com/LiteLDev/bds")]
  [InlineData("1.26.70.3", "minecraft#windows")]
  public async Task Setup_DependencyFitsTheGame_IsReusedLocally(string game, string key) {
    using ConformanceEngine ws = new(available: [Pkg(App, deps: (Lib, "*"))], serveBuilds: true);
    ws.WriteState([
      ws.Install(Pkg(Lib, deps: (key, "^1.26.0")), false, "provided"),
      ws.Install(Pkg(Other, deps: (Lib, "*")), true, "provided"),
    ]);

    SetupPlan plan = await ws.Engine.PlanSetupAsync(
        new SetupRequest(game, "windows", Loader: false, null, [App]), Ct);

    Assert.Empty(plan.LeftOut);
    Assert.Contains(plan.Packages, p => p.Identity == App && p.Action == "install");
    Assert.DoesNotContain(plan.Packages, p => p.Identity == Lib);
    Assert.DoesNotContain(Lib, ws.Queried);
  }

  // REQ-WKS-002: a setup resolves from its source an installed dependency that does not fit the
  // game it chooses.
  [Theory]
  [InlineData("1.26.70.3", "minecraft")]
  [InlineData("1.26.70", "github.com/LiteLDev/bds")]
  public async Task Setup_DependencyDoesNotFitTheGame_IsResolvedFromItsSource(
      string game, string key) {
    using ConformanceEngine ws = new(
        available: [
          Pkg(Lib, "2.0.0", deps: (key, "^1.26.0")),
          Pkg(Lib, deps: (key, "<1.26.65")),
          Pkg(App, deps: (Lib, "*")),
        ],
        serveBuilds: true);
    ws.WriteState([ws.Install(Pkg(Lib, deps: (key, "<1.26.65")), false, "provided")]);

    SetupPlan plan = await ws.Engine.PlanSetupAsync(
        new SetupRequest(game, "windows", Loader: false, null, [App]), Ct);

    Assert.Contains(plan.Packages, p => p.Identity == Lib && p.Version == "2.0.0");
    Assert.Contains(Lib, ws.Queried);
  }

  // REQ-WKS-002: updating a pack to another game does not try an installed dependency that does
  // not fit that game, so that what only that dependency needs is never read.
  [Fact]
  public async Task Update_PackForAnotherGame_DoesNotTryUnfitInstalledDependency() {
    const string Pack = "provided.example/pack";
    const string Probe = "provided.example/probe";
    FixturePackage old = Pkg(Lib, deps: [(Probe, "*"), ("minecraft", "<1.26.65")]);
    using ConformanceEngine ws = new(
        available: [
          Pkg(Pack, "2.0.0", deps: [("@modpack", "*"), ("minecraft", ">=1.26.70"), (Lib, "*")]),
          Pkg(Lib, "2.0.0", deps: ("minecraft", ">=1.26.70")),
          old,
          Pkg(Probe),
        ],
        serveBuilds: true);
    ws.WriteState([
      ws.Install(old, false, "provided"),
      ws.Install(Pkg(Pack, deps: [("@modpack", "*"), ("minecraft", "<1.26.65"), (Lib, "*")]),
          true, "provided"),
    ]);

    IReadOnlyList<PlannedPackage> plan = await ws.Engine.PlanAsync([Pack], true, Ct);

    Assert.Contains(plan, p => p.Identity == Lib && p.Version == "2.0.0");
    Assert.Contains(Lib, ws.Queried);
    Assert.DoesNotContain(Probe, ws.Queried);
  }

  // REQ-WKS-005: a plan reports its changes without checking file conflicts, which a dry run does.
  [Fact]
  public async Task Plan_FileConflict_IsLeftToTheDryRun() {
    using ConformanceEngine ws = new(available: [Pkg(App, dest: "shared")]);
    ws.WriteState([ws.Install(Pkg(Lib, dest: "shared"), true, "provided")]);

    PlannedPackage planned = Assert.Single(await ws.Engine.PlanAsync([App], false, Ct));
    LipException error = await Assert.ThrowsAnyAsync<LipException>(
        () => ws.Engine.InstallAsync([App], new OperationOptions(DryRun: true), Ct));

    Assert.Equal((App, "install"), (planned.Identity, planned.Action));
    Assert.Contains(ws.Messages, m => m.Contains(App, StringComparison.Ordinal)
        && m.Contains("install", StringComparison.OrdinalIgnoreCase));
    Assert.Equal(ErrorCodes.PkgFileConflict, error.Code);
  }
}
