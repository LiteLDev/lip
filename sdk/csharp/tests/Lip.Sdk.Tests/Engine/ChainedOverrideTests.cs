using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Lip.Sdk.Internal.Engine;

namespace Lip.Sdk.Tests.Engine;

// REQ-WKS-003, INV-WKS-002
/// Chains of overrides of one file (protocol/lip-workspace.7.scd, "Installing and
/// uninstalling"): when a package in the middle of a chain is uninstalled without being
/// replaced, the package above it takes over its override.
public sealed class ChainedOverrideTests {
  private const string Shared = "shared";
  private const string A = "provided.example/a";
  private const string B = "provided.example/b";
  private const string C = "provided.example/c";
  private const string D = "provided.example/d";
  private const string Holder = "provided.example/holder";

  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  private static FixturePackage Pkg(
      string id, string version = "1.0.0", string dest = Shared,
      params (string Key, string Range)[] deps) =>
      new(id, version, "", [.. deps.Select(d => KeyValuePair.Create(d.Key, d.Range))],
          Dest: dest);

  private static string BackupOf(string owner) =>
      Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"file of {owner}")));

  private static string BackupPath(ConformanceEngine ws, string owner) =>
      ws.PathOf($".lip/overrides/{BackupOf(owner)}");

  /// The record of a package that overrides the file of owner, whose saved copy is executable.
  private static JsonObject Over(
      ConformanceEngine ws, FixturePackage package, string owner, bool isExplicit = true,
      bool executable = true) {
    ws.WriteFile($".lip/overrides/{BackupOf(owner)}", $"file of {owner}");
    JsonObject record = ws.Install(package, isExplicit, "provided");
    JsonObject entry = new() {
      ["path"] = Shared,
      ["owner"] = owner,
      ["backup"] = BackupOf(owner),
    };
    if (executable) {
      entry["executable"] = true;
    }

    record["overrides"] = new JsonArray(entry);
    return record;
  }

  private static JsonNode Record(ConformanceEngine ws, string id) =>
      ws.ReadState()["packages"]!.AsArray().Single(p => ConformanceEngine.IdentityOf(p!) == id)!;

  private static JsonNode OnlyOverride(ConformanceEngine ws, string id) =>
      Assert.Single(Record(ws, id)["overrides"]!.AsArray())!;

  private static string Content(ConformanceEngine ws) => File.ReadAllText(ws.PathOf(Shared));

  private static void AssertTakenOver(ConformanceEngine ws, string overrider) {
    JsonNode entry = OnlyOverride(ws, overrider);
    Assert.Equal(Shared, (string?)entry["path"]);
    Assert.Equal(A, (string?)entry["owner"]);
    Assert.Equal(BackupOf(A), (string?)entry["backup"]);
    Assert.True((bool?)entry["executable"]);
    Assert.True(File.Exists(BackupPath(ws, A)), "The inherited backup was pruned.");
    Assert.False(File.Exists(BackupPath(ws, B)), "The replaced backup was kept.");
  }

  private static void AssertRestored(ConformanceEngine ws) {
    Assert.Equal($"file of {A}", Content(ws));
    if (!OperatingSystem.IsWindows()) {
      Assert.True(File.GetUnixFileMode(ws.PathOf(Shared)).HasFlag(UnixFileMode.UserExecute));
    }
  }

  // REQ-WKS-003
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Uninstall_MiddleOfChain_HandsItsOverrideToTheOverrider(bool noDependencies) {
    using ConformanceEngine ws = new();
    ws.WriteState([
      ws.Install(Pkg(A), true, "provided"),
      Over(ws, Pkg(B), A),
      Over(ws, Pkg(C), B, executable: false),
    ]);

    await ws.Engine.UninstallAsync([B], new OperationOptions(NoDependencies: noDependencies), Ct);

    AssertTakenOver(ws, C);
    Assert.Equal("data", Content(ws));

    await ws.Engine.UninstallAsync([C], new OperationOptions(), Ct);

    AssertRestored(ws);
  }

  // REQ-WKS-003
  [Fact]
  public async Task Uninstall_SeveralLinksOfChain_WalksThroughThem() {
    using ConformanceEngine ws = new();
    ws.WriteState([
      ws.Install(Pkg(A), true, "provided"),
      Over(ws, Pkg(B), A),
      Over(ws, Pkg(C), B, executable: false),
      Over(ws, Pkg(D), C, executable: false),
    ]);

    await ws.Engine.UninstallAsync([B, C], new OperationOptions(), Ct);

    AssertTakenOver(ws, D);
    Assert.False(File.Exists(BackupPath(ws, C)));
  }

  // REQ-WKS-003
  [Fact]
  public async Task Uninstall_LinkOverridingAnotherFile_DropsTheOverride() {
    using ConformanceEngine ws = new();
    JsonObject middle = Over(ws, Pkg(B), A);
    middle["overrides"]![0]!["path"] = "elsewhere";
    middle["files"]!.AsArray().Add("elsewhere");
    ws.WriteState([ws.Install(Pkg(A), true, "provided"), middle, Over(ws, Pkg(C), B)]);

    await ws.Engine.UninstallAsync([B], new OperationOptions(), Ct);

    Assert.Null(Record(ws, C)["overrides"]);
  }

  // REQ-WKS-003
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Uninstall_WholeChainBelow_DropsTheOverride(bool noDependencies) {
    using ConformanceEngine ws = new();
    ws.WriteState([
      ws.Install(Pkg(A), true, "provided"),
      Over(ws, Pkg(B), A),
      Over(ws, Pkg(C), B),
    ]);

    await ws.Engine.UninstallAsync(
        [A, B], new OperationOptions(NoDependencies: noDependencies), Ct);

    Assert.Null(Record(ws, C)["overrides"]);
    Assert.Equal("data", Content(ws));
    Assert.False(File.Exists(BackupPath(ws, A)));
  }

  // REQ-WKS-003: the file of the owner below is restored, also when the link between them
  // preserves it and so restores nothing itself.
  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(true, true)]
  public async Task Uninstall_OverriderWithTheLinkBelow_RestoresTheOwnersFile(
      bool noDependencies, bool preserved) {
    using ConformanceEngine ws = new();
    JsonObject middle = Over(ws, Pkg(B), A);
    if (preserved) {
      middle["manifest"]!["variants"]![""]![0]!["preserve"] = new JsonArray(Shared);
    }

    ws.WriteState([ws.Install(Pkg(A), true, "provided"), middle, Over(ws, Pkg(C), B)]);

    await ws.Engine.UninstallAsync(
        [B, C], new OperationOptions(NoDependencies: noDependencies), Ct);

    AssertRestored(ws);
  }

  // REQ-WKS-003: an update that drops the link and replaces the owner below installs the
  // overrider again over the new owner.
  [Fact]
  public async Task Update_ReplacedOwnerBelowRemovedLink_ReinstallsTheOverrider() {
    FixturePackage top = Pkg(C, deps: (A, "*"));
    using ConformanceEngine ws = new(available: [
      Pkg(A, "1.1.0"),
      top,
      Pkg(Holder, "1.1.0", "holder", (A, "^1.1.0")),
    ]);
    ws.WriteState([
      ws.Install(Pkg(A), false, "provided"),
      Over(ws, Pkg(B, deps: (A, "*")), A, isExplicit: false),
      Over(ws, top, B),
      ws.Install(Pkg(Holder, dest: "holder", deps: (B, "*")), true, "provided"),
    ]);
    ws.WriteFile(Shared, "stale");

    IReadOnlyList<PlannedPackage> plan = await ws.Engine.PlanAsync([Holder], true, Ct);
    await ws.Engine.UpdateAsync([Holder], new OperationOptions(), Ct);

    Assert.Contains(plan, p => p.Identity == C && p.Action == "replace");
    Assert.Equal("1.1.0", (string?)Record(ws, A)["manifest"]!["version"]);
    Assert.Equal("data", Content(ws));
    JsonNode entry = OnlyOverride(ws, C);
    Assert.Equal(A, (string?)entry["owner"]);
    Assert.Equal(
        Convert.ToHexStringLower(SHA256.HashData("data"u8.ToArray())), (string?)entry["backup"]);
  }

  // REQ-WKS-003: an update that drops the link alone hands its override over.
  [Fact]
  public async Task Update_RemovedLink_HandsItsOverrideOver() {
    using ConformanceEngine ws = new(available: [Pkg(Holder, "1.1.0", "holder")]);
    ws.WriteState([
      ws.Install(Pkg(A), true, "provided"),
      Over(ws, Pkg(B), A, isExplicit: false),
      Over(ws, Pkg(C), B, executable: false),
      ws.Install(Pkg(Holder, dest: "holder", deps: (B, "*")), true, "provided"),
    ]);

    await ws.Engine.UpdateAsync([Holder], new OperationOptions(), Ct);

    AssertTakenOver(ws, C);
  }
}
