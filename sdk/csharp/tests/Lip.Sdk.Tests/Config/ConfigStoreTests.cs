using System.Text.Json;
using Lip.Sdk.Config;
using Lip.Sdk.Host;

namespace Lip.Sdk.Tests.Config;

/// The configuration that the host stores (protocol/lip-sdk.3.scd, "config" and "Host
/// interfaces"; protocol/config.toml.5.scd).
public sealed class ConfigStoreTests {
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  private static readonly string s_workspace = Path.GetFullPath(
      Path.Join(Path.GetTempPath(), "lip-config-" + Guid.NewGuid().ToString("N")));

  private static Dictionary<string, string> Values(JsonElement values) =>
      values.EnumerateObject().ToDictionary(member => member.Name, member => member.Value.GetString()!);

  private static Dictionary<string, string?> Result(IReadOnlyList<Setting> settings) =>
      settings.ToDictionary(setting => setting.Key, setting => setting.Value);

  // REQ-CFG-001, REQ-CFG-002, REQ-CFG-003, REQ-CFG-004, INV-SDK-001
  [Fact]
  public async Task Store_SharedCases() {
    using JsonDocument fixture = Conformance.Json("config", "cases.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement test in fixture.RootElement.GetProperty("store").EnumerateArray()) {
      count++;
      try {
        await Check(test);
      }
      catch (Exception ex) {
        failures.Add($"{test.GetProperty("description").GetString()}: {ex.Message}");
      }
    }

    Conformance.AssertNone(failures, count, 29);
  }

  private static async Task Check(JsonElement test) {
    JsonElement stored = test.GetProperty("stored");
    MemoryConfig? provider = stored.ValueKind == JsonValueKind.Null
        ? null
        : new MemoryConfig {
          User = Values(stored.GetProperty("user")),
          Workspace = Values(stored.GetProperty("workspace")),
        };
    WarningReporter reporter = new();
    ConfigStore store = Lip.Sdk.Config.Config.Open(
        new HostServices(TestEnvironment.Instance, Reporter: reporter, ConfigProvider: provider),
        test.TryGetProperty("noWorkspace", out _) ? null : s_workspace);
    Scope scope = test.GetProperty("scope").GetString() == "user" ? Scope.User : Scope.Workspace;
    string key = test.TryGetProperty("key", out JsonElement k) ? k.GetString()! : "";
    string value = test.TryGetProperty("value", out JsonElement v) ? v.GetString()! : "";
    string operation = test.GetProperty("operation").GetString()!;

    Dictionary<string, string?>? listed = null;
    string? got = null;
    async Task Run() {
      switch (operation) {
        case "get":
          got = await store.GetAsync(scope, key, Token);
          break;
        case "list":
          listed = Result(await store.ListAsync(scope, Token));
          break;
        case "set":
          await store.SetAsync(scope, key, value, Token);
          break;
        case "delete":
          await store.DeleteAsync(scope, key, Token);
          break;
        default:
          Assert.Fail(operation);
          break;
      }
    }

    if (test.TryGetProperty("error", out JsonElement error)) {
      LipException ex = await Assert.ThrowsAsync<LipException>(Run);
      Assert.Equal(error.GetString(), ex.Code);
      Assert.Empty(provider?.Calls ?? []);
      return;
    }

    await Run();
    if (operation == "list") {
      Assert.Equal(
          test.GetProperty("result").EnumerateObject()
              .ToDictionary(member => member.Name, member => member.Value.GetString()),
          listed);
    } else if (operation == "get") {
      Assert.Equal(test.GetProperty("result").GetString(), got);
    }

    string[] warnings = test.TryGetProperty("warnings", out JsonElement expected)
        ? [.. expected.EnumerateArray().Select(name => name.GetString()!)]
        : [];
    Assert.Equal(warnings.Length, reporter.Warnings.Count);
    foreach ((string name, string warning) in warnings.Zip(reporter.Warnings)) {
      Assert.Contains(name, warning, StringComparison.Ordinal);
      Assert.DoesNotContain("example.com", warning, StringComparison.Ordinal);
    }

    if (test.TryGetProperty("after", out JsonElement after)) {
      Assert.Equal(Values(after.GetProperty("user")), provider!.User);
      Assert.Equal(Values(after.GetProperty("workspace")), provider.Workspace);
    }
  }

  // REQ-CFG-001: the workspace is given as an absolute path, and no file is read or written.
  [Fact]
  public async Task Store_CallsOnlyTheProvider() {
    DirectoryInfo root = Directory.CreateTempSubdirectory("lip-config-");
    try {
      string lip = root.CreateSubdirectory(".lip").FullName;
      string file = Path.Join(lip, "config.toml");
      File.WriteAllText(file, "format = 4\nrestart = \"on-failure\"\n");
      MemoryConfig provider = new();
      ConfigStore store = Lip.Sdk.Config.Config.Open(
          new HostServices(TestEnvironment.Instance, ConfigProvider: provider),
          Path.GetRelativePath(Environment.CurrentDirectory, root.FullName));

      Assert.Equal("never", await store.GetAsync(Scope.Workspace, "restart", Token));
      await store.SetAsync(Scope.User, "language", "en", Token);
      await store.SetAsync(Scope.Workspace, "restart", "on-failure", Token);
      await store.DeleteAsync(Scope.Workspace, "restart", Token);

      Assert.Equal(
          [
            $"get {root.FullName} restart",
            "set user language en",
            $"set {root.FullName} restart on-failure",
            $"delete {root.FullName} restart",
          ],
          provider.Calls);
      Assert.Equal([file], Directory.GetFiles(root.FullName, "*", SearchOption.AllDirectories));
      Assert.Equal("format = 4\nrestart = \"on-failure\"\n", File.ReadAllText(file));
    }
    finally {
      root.Delete(recursive: true);
    }
  }

  private static Func<ConfigStore, Task>[] Operations => [
    store => store.GetAsync(Scope.User, "language", Token),
    store => store.ListAsync(Scope.User, Token),
    store => store.SetAsync(Scope.User, "language", "en", Token),
    store => store.DeleteAsync(Scope.User, "language", Token),
  ];

  // REQ-CFG-007
  [Fact]
  public async Task Store_FailureOfTheProvider_IsTheErrorOfTheHost() {
    MemoryConfig provider = new();
    ConfigStore store = Lip.Sdk.Config.Config.Open(
        new HostServices(TestEnvironment.Instance, ConfigProvider: provider));
    foreach (Func<ConfigStore, Task> operation in Operations) {
      provider.Failure = new LipException("ERR_HOST_CONFIG", "no settings");
      Assert.Same(
          provider.Failure, await Assert.ThrowsAsync<LipException>(() => operation(store)));

      provider.Failure = new IOException("no disk");
      Assert.Same(provider.Failure, await Assert.ThrowsAsync<IOException>(() => operation(store)));

      provider.Failure = new OperationCanceledException();
      LipException cancelled = await Assert.ThrowsAsync<LipException>(() => operation(store));
      Assert.Equal(ErrorCodes.PkgTaskCancelled, cancelled.Code);
    }
  }

  [Fact]
  public async Task Store_Cancelled_CallsNoProvider() {
    MemoryConfig provider = new();
    ConfigStore store = Lip.Sdk.Config.Config.Open(
        new HostServices(TestEnvironment.Instance, ConfigProvider: provider));
    CancellationToken cancelled = new(canceled: true);
    foreach (Func<Task> operation in (Func<Task>[])[
        () => store.GetAsync(Scope.User, "language", cancelled),
        () => store.ListAsync(Scope.User, cancelled),
        () => store.SetAsync(Scope.User, "language", "en", cancelled),
        () => store.DeleteAsync(Scope.User, "language", cancelled),
    ]) {
      LipException ex = await Assert.ThrowsAsync<LipException>(operation);
      Assert.Equal(ErrorCodes.PkgTaskCancelled, ex.Code);
    }

    Assert.Empty(provider.Calls);
  }
}
