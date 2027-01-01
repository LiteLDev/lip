using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Internal.Engine;

namespace Lip.Sdk.Tests.Engine;

// REQ-WKS-002, REQ-WKS-003, REQ-WKS-004, REQ-WKS-005, INV-WKS-002, INV-SDK-001
/// The cases of tests/sdk/conformance/engine/uninstall.json and the invariant of uninstalling
/// (protocol/lip-workspace.7.scd, "Valid states", "Operations", "The game"; protocol/lip-sdk.3.scd,
/// "Planning"), through the public engine API.
public sealed class UninstallConformanceTests {
  private static readonly Lazy<Dictionary<string, JsonElement>> s_cases = new(() => {
    using JsonDocument document = Conformance.Json("engine", "uninstall.json");
    return document.RootElement.GetProperty("cases").EnumerateArray()
        .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.Clone());
  });

  private static readonly string[] s_caseKeys = [
    "name", "requirements", "side", "legacyRoleVariants", "game", "reportedGame", "available",
    "installed", "operation", "requests", "dryRun", "noDependencies", "expect",
  ];

  private static readonly string[] s_packageKeys = [
    "id", "version", "variant", "deps", "assets", "hook", "explicit", "source", "ref", "commit",
  ];

  private static readonly string[] s_expectKeys = [
    "error", "packages", "offline", "noNetwork", "queried", "notQueried", "plan", "noAssets",
    "assetsUsed", "reports", "unordered",
  ];

  public static TheoryData<string> Cases => [.. s_cases.Value.Keys];

  // REQ-WKS-002, REQ-WKS-003, REQ-WKS-004, REQ-WKS-005, INV-SDK-001
  [Theory]
  [MemberData(nameof(Cases))]
  public async Task Case(string name) {
    JsonElement fixture = s_cases.Value[name];
    AssertKnown(fixture, s_caseKeys);
    string operation = fixture.GetProperty("operation").GetString()!;
    string? game = fixture.TryGetProperty("game", out _)
        ? Conformance.StringOrNull(fixture, "game")
        : "1.26.60.6";
    string? reportedGame = fixture.TryGetProperty("reportedGame", out _)
        ? Conformance.StringOrNull(fixture, "reportedGame")
        : game;
    using ConformanceEngine ws = new(
        String(fixture, "side") ?? "server",
        game,
        reportedGame,
        Flag(fixture, "legacyRoleVariants"),
        [.. Items(fixture, "available").Select(Package)],
        serveBuilds: operation == "planSetup");

    List<(FixturePackage Package, JsonObject Record)> installed = [
      .. Items(fixture, "installed").Select(item => {
        FixturePackage package = Package(item);
        return (package, ws.Install(
            package, item.GetProperty("explicit").GetBoolean(), String(item, "source")!,
            String(item, "commit"), String(item, "ref")));
      }),
    ];
    ws.WriteState(installed.Select(i => i.Record));
    JsonObject before = ws.ReadState();

    string[] requests = [.. Strings(fixture, "requests")];
    OperationOptions options = new(
        DryRun: Flag(fixture, "dryRun"), NoDependencies: Flag(fixture, "noDependencies"));
    CancellationToken ct = TestContext.Current.CancellationToken;
    IReadOnlyList<PlannedPackage> plan = [];
    Exception? error = await Record.ExceptionAsync(async () => {
      switch (operation) {
        case "install":
          await ws.Engine.InstallAsync(requests, options, ct);
          break;
        case "update":
          await ws.Engine.UpdateAsync(requests, options, ct);
          break;
        case "uninstall":
          await ws.Engine.UninstallAsync(requests, options, ct);
          break;
        case "plan":
          plan = await ws.Engine.PlanAsync(requests, update: false, ct);
          break;
        case "planUpdate":
          plan = await ws.Engine.PlanAsync(requests, update: true, ct);
          break;
        case "planSetup":
          plan = (await ws.Engine.PlanSetupAsync(
              new SetupRequest(game, ws.BuildHint, Loader: false, null, requests), ct)).Packages;
          break;
        default:
          Assert.Fail($"Unknown operation '{operation}'.");
          break;
      }
    });

    JsonElement expect = fixture.GetProperty("expect");
    AssertKnown(expect, s_expectKeys);
    JsonObject after = ws.ReadState();
    if (String(expect, "error") is { } code) {
      Assert.Equal(code, Assert.IsAssignableFrom<LipException>(error).Code);
      Assert.True(JsonNode.DeepEquals(before, after), $"The state changed: {after}");
    } else {
      Assert.True(error is null, $"{error}\nRequests: {string.Join(", ", ws.Requests)}");
      List<(string, string, bool)> expected = [
        .. expect.GetProperty("packages").EnumerateArray().Select(p => (
            String(p, "identity")!, String(p, "version")!, Flag(p, "explicit"))),
      ];
      List<(string, string, bool)> actual = [
        .. after["packages"]!.AsArray().Select(p => (
            ConformanceEngine.IdentityOf(p!), (string)p!["manifest"]!["version"]!,
            (bool)p["explicit"]!)),
      ];
      if (operation == "uninstall" && !Flag(expect, "unordered")) {
        Assert.Equal(expected, actual);
      } else {
        Assert.Equal(expected.Order(), actual.Order());
      }

      foreach ((FixturePackage package, _) in installed) {
        if (!expected.Any(e => e.Item1 == package.Identity)) {
          Assert.False(File.Exists(ws.PathOf(package.File)), $"{package.File} was not removed.");
        }
      }

      Assert.True(
          JsonNode.DeepEquals(before["game"], after["game"]),
          $"The game changed: {after["game"]}");
    }

    if (Flag(expect, "offline")) {
      Assert.Empty(ws.Requests);
      Assert.Empty(ws.Queried);
    }

    if (Flag(expect, "noNetwork")) {
      Assert.Empty(ws.Requests);
    }

    foreach (string location in Strings(expect, "queried")) {
      Assert.Contains(location, ws.Queried);
    }

    foreach (string location in Strings(expect, "notQueried")) {
      Assert.DoesNotContain(location, ws.Queried);
    }

    if (expect.TryGetProperty("plan", out _)) {
      Assert.Equal(
          Items(expect, "plan").Select(
              p => (String(p, "identity")!, String(p, "version")!, String(p, "action")!)),
          plan.Select(p => (p.Identity, p.Version, p.Action)));
    }

    if (Flag(expect, "noAssets")) {
      Assert.Equal(0, ws.AssetRequests);
      Assert.Equal(0, ws.PlanInstallCalls);
    }

    if (Flag(expect, "assetsUsed")) {
      Assert.True(ws.AssetRequests > 0, "No asset was requested.");
      Assert.True(ws.PlanInstallCalls > 0, "PlanInstallAsync was not called.");
    }

    if (String(expect, "reports") is { } text) {
      Assert.Contains(ws.Messages, m => m.Contains(text, StringComparison.Ordinal));
    }

    if (operation == "uninstall") {
      Assert.Equal(0, ws.GameCalls);
    }
  }

  // INV-WKS-002
  [Fact]
  public async Task Uninstall_KeepsReachableRecordsUnchangedAndInOrder() {
    const int seed = 571;
    Random random = new(seed);
    string[] sources = ["git", "git", "provided", "url", "local", "store"];
    string[] ranges = ["*", "^1.0.0", "~1.2.0", ">=1.2.3 <2.0.0", "1.2.3"];
    string[] refs = ["", "@1.2.3", "@branch:main", "@tag:stable"];
    for (int trial = 0; trial < 120; trial++) {
      int count = random.Next(2, 13);
      List<int>[] deps = new List<int>[count];
      bool[] isExplicit = new bool[count];
      for (int i = 0; i < count; i++) {
        deps[i] = [.. Enumerable.Range(0, i).Where(_ => random.Next(100) < 25)];
        isExplicit[i] = i == count - 1 || random.Next(100) < 35;
      }

      int[] candidates = [.. Enumerable.Range(0, count).Where(i => isExplicit[i])];
      HashSet<int> removed = [.. candidates.Where(_ => random.Next(2) == 0)];
      if (removed.Count == 0) {
        removed.Add(candidates[random.Next(candidates.Length)]);
      }

      HashSet<int> kept = [];
      Stack<int> pending = new(candidates.Where(i => !removed.Contains(i)));
      while (pending.TryPop(out int next)) {
        if (kept.Add(next)) {
          deps[next].ForEach(pending.Push);
        }
      }

      using ConformanceEngine ws = new();
      FixturePackage[] packages = new FixturePackage[count];
      JsonObject[] records = new JsonObject[count];
      for (int i = 0; i < count; i++) {
        string source = sources[random.Next(sources.Length)];
        string host = source == "provided" ? "provided.example" : "example.com";
        List<KeyValuePair<string, string>> edges = [
          .. deps[i].Select(d => KeyValuePair.Create(
              packages[d].Identity, ranges[random.Next(ranges.Length)])),
        ];
        if (random.Next(4) == 0) {
          edges.Add(KeyValuePair.Create("minecraft", random.Next(2) == 0 ? "^1.26.0" : "^1.20.0"));
        }

        packages[i] = new FixturePackage(
            $"{host}/p{i}", "1.2.3", random.Next(5) == 0 ? "alt" : "", edges);
        string commit = $"{trial:x20}{i:x20}";
        string reference = packages[i].Identity
            + (source == "git" ? refs[random.Next(refs.Length)] : "");
        JsonObject record = ws.Install(packages[i], isExplicit[i], source, commit, reference);
        if (random.Next(3) == 0) {
          record["manifest"]!["info"] = new JsonObject {
            ["name"] = $"Package {i}",
            ["tags"] = new JsonArray("a", "b"),
          };
          record["manifest"]!["x-extra"] = new JsonObject { ["n"] = i };
        }

        if (random.Next(3) == 0) {
          record["asset_data"] = new JsonObject { ["mcpack"] = new JsonObject { ["n"] = i } };
        }

        if (random.Next(3) == 0) {
          record["hooks_confirmed"] = $"{i:x64}";
        }

        records[i] = record;
      }

      int[] order = [.. Enumerable.Range(0, count)];
      random.Shuffle(order);
      ws.WriteState(order.Select(i => records[i]));
      JsonObject before = ws.ReadState();
      JsonArray expected = [];
      for (int k = 0; k < count; k++) {
        if (kept.Contains(order[k])) {
          JsonNode record = before["packages"]![k]!.DeepClone();
          if (removed.Contains(order[k])) {
            record["explicit"] = false;
          }

          expected.Add(record);
        }
      }

      string context = $"Seed {seed}, trial {trial}, uninstalling"
          + $" {string.Join(", ", removed.Select(i => packages[i].Identity))} of {before}";
      Exception? error = await Record.ExceptionAsync(() => ws.Engine.UninstallAsync(
          [.. removed.Select(i => packages[i].Identity)], new OperationOptions(),
          TestContext.Current.CancellationToken));
      Assert.True(error is null, $"{context}: {error}");

      JsonObject after = ws.ReadState();
      Assert.True(
          JsonNode.DeepEquals(expected, after["packages"]),
          $"{context}\nExpected {expected}\nActual {after["packages"]}");
      Assert.True(JsonNode.DeepEquals(before["game"], after["game"]), context);
      Assert.True(ws.Requests.IsEmpty, $"{context}: {string.Join(", ", ws.Requests)}");
      Assert.True(ws.Queried.IsEmpty, $"{context}: {string.Join(", ", ws.Queried)}");
      Assert.Equal(0, ws.GameCalls);
      for (int i = 0; i < count; i++) {
        Assert.Equal(kept.Contains(i), File.Exists(ws.PathOf(packages[i].File)));
      }
    }
  }

  private static FixturePackage Package(JsonElement item) {
    AssertKnown(item, s_packageKeys);
    return new FixturePackage(
        String(item, "id")!,
        String(item, "version")!,
        String(item, "variant") ?? "",
        item.TryGetProperty("deps", out JsonElement deps)
            ? [.. deps.EnumerateObject().Select(d => KeyValuePair.Create(d.Name, d.Value.GetString()!))]
            : null,
        [.. Strings(item, "assets")],
        String(item, "hook"));
  }

  private static void AssertKnown(JsonElement item, string[] known) {
    foreach (JsonProperty property in item.EnumerateObject()) {
      Assert.Contains(property.Name, known);
    }
  }

  private static string? String(JsonElement item, string name) =>
      item.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;

  private static bool Flag(JsonElement item, string name) =>
      item.TryGetProperty(name, out JsonElement value) && value.GetBoolean();

  private static IEnumerable<JsonElement> Items(JsonElement item, string name) =>
      item.TryGetProperty(name, out JsonElement value) ? value.EnumerateArray() : [];

  private static IEnumerable<string> Strings(JsonElement item, string name) =>
      Items(item, name).Select(v => v.GetString()!);
}
