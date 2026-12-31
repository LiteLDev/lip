using System.Text.Json;
using System.Text.Json.Nodes;
using SdkEngine = Lip.Sdk.Engine.Engine;

namespace Lip.Sdk.Tests.Engine;

// REQ-WKS-006, REQ-WKS-007, REQ-WKS-008, REQ-WKS-009, INV-WKS-003
/// The cases of tests/sdk/conformance/engine/concurrency.json and the invariant of concurrent
/// operations (protocol/lip-sdk.3.scd, "Concurrent operations"; protocol/lip-workspace.7.scd,
/// "Installing and uninstalling"), through the public engine API.
public sealed class ConcurrencyConformanceTests {
  private static readonly Lazy<Dictionary<string, JsonElement>> s_cases = new(() => {
    using JsonDocument document = Conformance.Json("engine", "concurrency.json");
    return document.RootElement.GetProperty("cases").EnumerateArray()
        .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.Clone());
  });

  private static readonly string[] s_caseKeys = [
    "name", "requirements", "concurrent", "sharedEngine", "barrier", "delay", "available",
    "installed", "calls", "expect",
  ];

  private static readonly string[] s_packageKeys = [
    "name", "version", "deps", "asset", "dest", "missing", "badPlace", "hook",
  ];

  private static readonly string[] s_callKeys = ["op", "requests", "cancel"];

  private static readonly string[] s_expectKeys = [
    "outcomes", "installed", "installedOneOf", "sameAsSerial",
  ];

  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  public static TheoryData<string> Cases => [.. s_cases.Value.Keys];

  // REQ-WKS-006, REQ-WKS-007, REQ-WKS-008, REQ-WKS-009
  [Theory]
  [MemberData(nameof(Cases))]
  public async Task Case(string name) {
    JsonElement fixture = s_cases.Value[name];
    AssertKnown(fixture, s_caseKeys);
    bool concurrent = Flag(fixture, "concurrent");
    List<ConcurrentPackage> available = [.. Items(fixture, "available").Select(Package)];
    List<ConcurrentPackage> installed = [.. Items(fixture, "installed").Select(Package)];
    List<ConcurrentCall> calls = [.. Items(fixture, "calls").Select(Call)];
    using ConcurrentWorkspace ws = new(available, installed);
    bool cancels = calls.Any(c => c.Cancel);
    ws.Barrier(Strings(fixture, "barrier"), hold: cancels);
    ws.Delay(Strings(fixture, "delay"), calls.SelectMany(c => c.Requests)
        .SelectMany(r => available.Where(p => p.Name == r).Select(p => p.AssetName)));

    SdkEngine shared = ws.Open(concurrent);
    CancellationTokenSource[] sources = [
      .. calls.Select(_ => CancellationTokenSource.CreateLinkedTokenSource(Ct)),
    ];
    TaskCompletionSource start = ConcurrentWorkspace.Signal();
    Task<string>[] running = [.. calls.Select((call, i) => {
      SdkEngine engine = Flag(fixture, "sharedEngine") ? shared : ws.Open(concurrent);
      return Task.Run(async () => {
        await start.Task;
        return await ws.Outcome(engine, call, sources[i].Token);
      }, Ct);
    })];
    start.SetResult();

    try {
      if (cancels) {
        await Task.WhenAny(ws.Reached, Task.WhenAll(running))
            .WaitAsync(ConcurrentWorkspace.Patience * 2, Ct);
        List<Task> cancelled = [];
        for (int i = 0; i < calls.Count; i++) {
          if (calls[i].Cancel) {
            await sources[i].CancelAsync();
            cancelled.Add(running[i]);
          }
        }

        try {
          await Task.WhenAll(cancelled).WaitAsync(ConcurrentWorkspace.Patience, Ct);
        }
        catch (TimeoutException) {
          Assert.Fail("The cancelled call did not return while its download was held.");
        }
        finally {
          ws.Release();
        }
      }

      string[] outcomes = await Task.WhenAll(running).WaitAsync(ConcurrentWorkspace.Patience * 3, Ct);
      Assert.False(ws.BarrierTimedOut, "The downloads did not overlap.");

      JsonElement expect = fixture.GetProperty("expect");
      AssertKnown(expect, s_expectKeys);
      List<string> expected = [];
      foreach (string outcome in Strings(expect, "outcomes")) {
        if (outcome == "*" && Flag(expect, "sameAsSerial")) {
          using ConcurrentWorkspace serial = new(available, installed);
          ConcurrentCall first = calls[0] with { Requests = [calls[0].Requests[0]] };
          expected.Add(await serial.Outcome(serial.Open(concurrent), first, Ct));
        } else {
          expected.Add(outcome);
        }
      }

      Assert.True(
          expected.Order(StringComparer.Ordinal).SequenceEqual(outcomes.Order(StringComparer.Ordinal)),
          $"Expected {string.Join(", ", expected)}; got {string.Join(", ", outcomes)}.\n{ws.Explain}");

      List<string> actual = ws.Installed();
      if (expect.TryGetProperty("installedOneOf", out JsonElement choices)) {
        Assert.Contains(choices.EnumerateArray(), choice => choice.EnumerateArray()
            .Select(c => c.GetString()!).Order(StringComparer.Ordinal).SequenceEqual(actual));
      } else {
        Assert.Equal(Strings(expect, "installed").Order(StringComparer.Ordinal), actual);
      }

      ws.AssertConsistent();
    }
    finally {
      foreach (CancellationTokenSource source in sources) {
        await source.CancelAsync();
        source.Dispose();
      }
    }
  }

  // INV-WKS-003
  [Fact]
  public async Task ConcurrentOperations_EqualSomeSerialExecution() {
    const int seed = 570;
    string cache = Path.Join(Path.GetTempPath(), "lip-pbt-" + Guid.NewGuid().ToString("N"));
    ConcurrentPackage[] packages = [
      new("lib", "1.0.0"),
      new("lib", "2.0.0"),
      new("a", "1.0.0", ["lib"]),
      new("a", "1.1.0", ["lib"], Range: "^2.0.0"),
      new("b", "1.0.0", ["lib"], Range: "^1.0.0"),
      new("c", "1.0.0", ["lib"], Dest: "pkgs/shared"),
      new("d", "1.0.0", Dest: "pkgs/shared"),
      new("d", "1.1.0", Dest: "pkgs/shared"),
    ];
    ConcurrentPackage[] initial = [.. packages.Where(p => p.Version == "1.0.0")];
    string[] names = ["lib", "a", "b", "c", "d"];
    string[] ops = ["install", "install", "install", "update", "uninstall"];
    Random random = new(seed);
    List<(ConcurrentPackage[] Before, ConcurrentCall[] Calls)> trials = [];
    for (int trial = 0; trial < 100; trial++) {
      ConcurrentPackage[] before = [.. initial.Where(_ => random.Next(3) == 0)];
      if (before.Any(p => p.Name == "c") && before.Any(p => p.Name == "d")) {
        before = [.. before.Where(p => p.Name != "d")];
      }

      if (before.Any(p => p.Deps is not null) && !before.Any(p => p.Name == "lib")) {
        before = [initial[0], .. before];
      }

      int count = random.Next(10) < 7 ? random.Next(2, 4) : 4;
      ConcurrentCall[] calls = [.. Enumerable.Range(0, count).Select(_ => {
        string op = ops[random.Next(ops.Length)];
        string first = names[random.Next(names.Length)];
        string second = names[random.Next(names.Length)];
        return new ConcurrentCall(
            op, op == "install" && first != second && random.Next(5) == 0 ? [first, second]
                : [first]);
      })];
      trials.Add((before, calls));
    }

    try {
      await Parallel.ForEachAsync(
          Enumerable.Range(0, trials.Count),
          new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = Ct },
          async (trial, _) => {
            (ConcurrentPackage[] before, ConcurrentCall[] calls) = trials[trial];
            string observed;
            using (ConcurrentWorkspace ws = new(packages, before, cache)) {
              SdkEngine shared = ws.Open();
              TaskCompletionSource start = ConcurrentWorkspace.Signal();
              Task<string>[] running = [.. calls.Select(call => {
                SdkEngine engine = trial % 2 == 0 ? shared : ws.Open();
                return Task.Run(async () => {
                  await start.Task;
                  return await ws.Outcome(engine, call, Ct);
                }, Ct);
              })];
              start.SetResult();
              string[] outcomes = await Task.WhenAll(running)
                  .WaitAsync(ConcurrentWorkspace.Patience * 2, Ct);
              ws.AssertConsistent();
              observed = Describe(ws, outcomes);
            }

            // The order that the recorded packages suggest is tried first.
            int[] guess = [.. Enumerable.Range(0, calls.Length).OrderBy(i => {
              int at = observed.IndexOf($"\"{ConcurrentPackage.IdOf(calls[i].Requests[0])}\"",
                  StringComparison.Ordinal);
              return at < 0 ? int.MaxValue : at;
            })];
            List<string> seen = [];
            foreach (int[] order in Permutations(guess)) {
              using ConcurrentWorkspace ws = new(packages, before, cache);
              SdkEngine engine = ws.Open(concurrent: false);
              string[] outcomes = new string[calls.Length];
              foreach (int i in order) {
                outcomes[i] = await ws.Outcome(engine, calls[i], Ct);
              }

              string serial = Describe(ws, outcomes);
              if (serial == observed) {
                return;
              }

              seen.Add(serial);
            }

            Assert.Fail($"Seed {seed}, trial {trial}: installed"
                + $" [{string.Join(", ", before.Select(p => p.Name))}], calls"
                + $" [{string.Join("; ", calls.Select(c => c.ToString()))}].\nObserved {observed}"
                + $"\nSerial:\n{string.Join("\n", seen.Distinct())}");
          });
    }
    finally {
      if (Directory.Exists(cache)) {
        Directory.Delete(cache, recursive: true);
      }
    }
  }

  private static string Describe(ConcurrentWorkspace ws, string[] outcomes) {
    JsonObject state = ws.Ws.ReadState();
    IEnumerable<string> files = ws.Snapshot()
        .Where(f => f.Key != ".lip/state.json").Select(f => $"{f.Key}={f.Value}");
    return $"{string.Join(",", outcomes)} {state.ToJsonString()} {string.Join(" ", files)}";
  }

  private static IEnumerable<int[]> Permutations(int[] items) {
    if (items.Length <= 1) {
      yield return items;
      yield break;
    }

    for (int i = 0; i < items.Length; i++) {
      int[] rest = [.. items.Where((_, j) => j != i)];
      foreach (int[] tail in Permutations(rest)) {
        yield return [items[i], .. tail];
      }
    }
  }

  private static ConcurrentPackage Package(JsonElement item) {
    AssertKnown(item, s_packageKeys);
    return new ConcurrentPackage(
        String(item, "name")!, String(item, "version")!, [.. Strings(item, "deps")],
        String(item, "asset"), String(item, "dest"), Flag(item, "missing"),
        Flag(item, "badPlace"), String(item, "hook"));
  }

  private static ConcurrentCall Call(JsonElement item) {
    AssertKnown(item, s_callKeys);
    return new ConcurrentCall(String(item, "op")!, [.. Strings(item, "requests")], Flag(item, "cancel"));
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
