using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;

namespace Lip.Sdk.Tests.Engine;

/// The configuration of an operation (protocol/lip-sdk.3.scd, "engine").
public sealed class EngineConfigTests : IDisposable {
  private readonly string _root = Directory.CreateTempSubdirectory("lip-engine-config-").FullName;
  private readonly string _package = Directory.CreateTempSubdirectory("lip-hooked-").FullName;

  public EngineConfigTests() {
    File.WriteAllText(Path.Join(_package, "lip.toml"), """
        format = 4
        id = "example.com/hooked"
        version = "1.0.0"
        [[variants.""]]
        side = "server"
        platform = "win-x64"
        hooks = { post_install = ["installed"], pre_uninstall = ["removed"] }
        [[variants."".assets]]
        type = "self"
        place = [{ src = "data", dest = "data" }]
        """);
    File.WriteAllText(Path.Join(_package, "data"), "x");
  }

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  public void Dispose() {
    Directory.Delete(_root, recursive: true);
    Directory.Delete(_package, recursive: true);
  }

  /// Answers every request with 404 and keeps the hosts asked, in order.
  private sealed class Refusing : HttpMessageHandler {
    public ConcurrentQueue<string> Hosts { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) {
      Hosts.Enqueue(request.RequestUri!.Host);
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) {
        RequestMessage = request,
        Content = new ByteArrayContent([]),
      });
    }
  }

  private sealed class Env(string root, Refusing network, string timeZone = "UTC") : IEnvironment {
    public string AppName => "test";
    public string UserAgent => "test";
    public string Platform => "win-x64";
    public string CacheDir => Path.Join(root, "cache");
    public string DataDir => Path.Join(root, "data");
    public string StateDir => Path.Join(root, "state");
    public string TimeZone => timeZone;
    public IReadOnlyList<string> Locales => [];
    public HttpMessageHandler Transport => network;
    public Uri? ProxyFor(Uri url) => null;
    public string? GetEnv(string name) => null;
  }

  private sealed class Commands : ICommandRunner {
    public List<string> Run { get; } = [];

    public Task<int> RunAsync(
        string directory, string command, IReadOnlyDictionary<string, string> env,
        IReporter output, CancellationToken cancellationToken) {
      Run.Add(command);
      return Task.FromResult(0);
    }
  }

  // REQ-CFG-005, INV-SDK-001: the proxy of the GitHub requests of an operation.
  [Fact]
  public async Task GithubProxy_SharedCases() {
    using JsonDocument fixture = Conformance.Json("config", "cases.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement test in fixture.RootElement.GetProperty("githubProxy").EnumerateArray()) {
      count++;
      Refusing network = new();
      string? stored = Conformance.StringOrNull(test, "stored");
      MemoryConfig? provider = test.GetProperty("provider").GetBoolean() ? new MemoryConfig() : null;
      if (stored is not null) {
        provider!.User["github_proxy"] = stored;
      }

      Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
          _root,
          new EngineOptions("client", "win-x64", Conformance.StringOrNull(test, "option")),
          new HostServices(
              new Env(Path.Join(_root, $"{count}"), network, test.GetProperty("timeZone").GetString()!),
              ConfigProvider: provider));
      await Assert.ThrowsAnyAsync<Exception>(
          () => engine.PlanAsync(["github.com/example/proxied@1.0.0"], update: false, Token));
      if (network.Hosts.FirstOrDefault() != test.GetProperty("host").GetString()) {
        failures.Add($"{test.GetProperty("description").GetString()}: asked"
            + $" {string.Join(", ", network.Hosts)}");
      }
    }

    Conformance.AssertNone(failures, count, 9);
  }

  // REQ-CFG-005: an open engine reads the configuration for each operation.
  [Fact]
  public async Task GithubProxy_ChangedBetweenOperations() {
    Refusing network = new();
    MemoryConfig provider = new();
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("client", "win-x64"),
        new HostServices(new Env(_root, network), ConfigProvider: provider));
    foreach (string proxy in (string[])["first.example", "second.example", "third.example"]) {
      provider.User["github_proxy"] = $"https://{proxy}/";
      network.Hosts.Clear();
      await Assert.ThrowsAnyAsync<Exception>(() => engine.InstallAsync(
          ["github.com/example/changed@1.0.0"], new OperationOptions(DryRun: true), Token));
      Assert.Equal(proxy, network.Hosts.FirstOrDefault());
    }
  }

  // REQ-CFG-006: run_hooks = false runs no hook command, for each operation anew.
  [Fact]
  public async Task RunHooks_TurnedOff_RunsNoCommand() {
    Commands commands = new();
    MemoryConfig provider = new() { User = { ["run_hooks"] = "false" } };
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("server", "win-x64"),
        new HostServices(
            TestEnvironment.Instance,
            GameProvider: new EngineFactoryTests.InstalledGame(),
            CommandRunner: commands,
            ConfigProvider: provider));

    await engine.InstallAsync([_package], new OperationOptions(), Token);
    Assert.True(File.Exists(Path.Join(_root, "data")));
    await engine.UninstallAsync(["example.com/hooked"], new OperationOptions(), Token);
    Assert.Empty(commands.Run);

    provider.User["run_hooks"] = "true";
    await engine.InstallAsync([_package], new OperationOptions(), Token);
    Assert.Equal(["installed"], commands.Run);
  }

  // REQ-CFG-007: an operation whose configuration cannot be read changes nothing.
  [Fact]
  public async Task UnreadableConfiguration_ChangesNothing() {
    MemoryConfig provider = new() { Failure = new LipException("ERR_HOST_CONFIG", "no settings") };
    Lip.Sdk.Engine.Engine engine = EngineFactory.Open(
        _root, new EngineOptions("server", "win-x64"),
        new HostServices(
            TestEnvironment.Instance, CommandRunner: new Commands(), ConfigProvider: provider));
    SetupRequest setup = new(null, "", Loader: false, null, []);
    foreach (Func<Task> operation in (Func<Task>[])[
        () => engine.PlanAsync([_package], update: false, Token),
        () => engine.PlanSetupAsync(setup, Token),
        () => engine.InstallAsync([_package], new OperationOptions(), Token),
        () => engine.UpdateAsync([], new OperationOptions(), Token),
        () => engine.UninstallAsync(["example.com/hooked"], new OperationOptions(), Token),
        () => engine.SetupAsync(setup, new OperationOptions(), Token),
    ]) {
      Assert.Same(provider.Failure, await Assert.ThrowsAsync<LipException>(operation));
    }

    Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
  }
}
