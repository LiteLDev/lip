using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Lip.Sdk.Internal.Engine;
using Lip.Sdk.Internal.Sources;

namespace Lip.Sdk.Tests.Engine;

/// The configuration that a host gives to a LipClient (protocol/lip-sdk.3.scd, "Host").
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

  private sealed class Commands : ICommandRunner {
    public List<string> Run { get; } = [];

    public Task<int> RunAsync(
        string directory, string command, IReadOnlyDictionary<string, string> env,
        IReporter output, CancellationToken cancellationToken) {
      Run.Add(command);
      return Task.FromResult(0);
    }
  }

  private static HostConfig? ConfigOf(JsonElement test) =>
      test.GetProperty("config") is { ValueKind: JsonValueKind.Object } config
          ? new HostConfig(
              config.GetProperty("githubProxy").GetString()!,
              config.GetProperty("ignoreScripts").GetBoolean())
          : null;

  // REQ-CFG-005, REQ-CFG-008, INV-SDK-001: the shared cases of the GitHub proxy.
  [Fact]
  public async Task GithubProxy_SharedCases() {
    using JsonDocument fixture = Conformance.Json("config", "cases.json");
    List<string> failures = [];
    int count = 0;
    foreach (JsonElement test in fixture.RootElement.GetProperty("githubProxy").EnumerateArray()) {
      count++;
      string description = test.GetProperty("description").GetString()!;
      Refusing network = new();
      Host host = new(
          new HostEnvironment("test", "test", Path.Join(_root, $"{count}", "cache"), network),
          new HostProfile("client", "win-x64"),
          ConfigOf(test));
      if (test.TryGetProperty("error", out JsonElement error)) {
        Assert.Equal(
            error.GetString(), Assert.Throws<LipException>(() => new LipClient(host)).Code);
        continue;
      }

      string expected = test.GetProperty("host").GetString()!;
      LipClient lip = new(host);
      foreach (Func<Task> request in (Func<Task>[])[
          () => lip.PlanAsync(
              _root, ["github.com/example/proxied@1.0.0"], update: false, Token),
          () => lip.ListRefsAsync(
              new Uri("https://github.com/example/proxied.git"), ["refs/tags/"], Token),
      ]) {
        network.Hosts.Clear();
        await Assert.ThrowsAnyAsync<Exception>(request);
        if (network.Hosts.FirstOrDefault() != expected) {
          failures.Add($"{description}: asked {string.Join(", ", network.Hosts)}");
        }
      }
    }

    Conformance.AssertNone(failures, count, 6);
  }

  // REQ-CFG-006, INV-SDK-001: the shared cases of turning off the hook commands.
  [Fact]
  public async Task IgnoreScripts_SharedCases() {
    using JsonDocument fixture = Conformance.Json("config", "cases.json");
    int count = 0;
    foreach (JsonElement test in fixture.RootElement.GetProperty("ignoreScripts").EnumerateArray()) {
      string root = Path.Join(_root, $"{count++}");
      Commands commands = new();
      LipClient lip = new(new Host(
          TestEnvironment.Instance,
          HostProfile.Server,
          ConfigOf(test),
          GameProvider: new WorkspaceOperationTests.InstalledGame(),
          CommandRunner: commands));
      OperationOptions options = new(IgnoreScripts: test.GetProperty("option").GetBoolean());

      await lip.InstallAsync(root, [_package], options, Token);
      Assert.True(File.Exists(Path.Join(root, "data")));
      await lip.UninstallAsync(root, ["example.com/hooked"], options, Token);

      Assert.Equal(
          test.GetProperty("run").GetBoolean() ? ["installed", "removed"] : [], commands.Run);
    }

    Assert.Equal(4, count);
  }
}
