using System.IO.Abstractions.TestingHelpers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Engine;
using Lip.Sdk.Host;
using Lip.Sdk.Tests.Mcmod;
using Lip.Sdk.Versions;

namespace Lip.Sdk.Tests.Acceptance;

/// A workspace of the server on a MockFileSystem, used through Engine with a host of its own
/// (HostServices): a game provider and a confirmer that record what they are asked (GameHost),
/// and a command runner that runs nothing. The messages to the user are recorded.
internal sealed class AcceptanceWorkspace {
  public AcceptanceWorkspace() {
    Root = OperatingSystem.IsWindows() ? @"C:\ws" : "/ws";
    Fs = new MockFileSystem(new Dictionary<string, MockFileData>(), currentDirectory: Root);
    Fs.AddDirectory(Root);
    Games = new GameHost(Fs, Root);
    RecordingReporter reporter = new(Messages);
    HostServices host = new(
        TestEnvironment.Instance,
        GameProvider: Games,
        CommandRunner: new NoCommands(),
        Reporter: reporter,
        Confirmer: Games);
    Engine = new Lip.Sdk.Engine.Engine(Fs, Root, EngineOptions.Server, host);
  }

  /// The game provider and the confirmer of the host.
  public GameHost Games { get; }

  public string Root { get; }

  public MockFileSystem Fs { get; }

  /// What the SDK told the user, in order.
  public List<string> Messages { get; } = [];

  public Lip.Sdk.Engine.Engine Engine { get; }

  public TestAcceptanceClient Client => new(this);

  /// The absolute path of a workspace-relative '/'-separated path.
  public string Path(string relative) =>
      Fs.Path.Combine([Root, .. relative.Split('/', StringSplitOptions.RemoveEmptyEntries)]);

  public void AddFile(string relative, string content) =>
      Fs.AddFile(Path(relative), new MockFileData(content));

  private const string Platform = WorkspaceHarness.Platform;

  public static string BuildOf(string version) => version switch {
    "1.21.0" => "1.21.0.03",
    "1.21.130" => "1.21.130.4",
    "1.26.60" => "1.26.60.6",
    _ => version + ".1",
  };

  public void AddGame(string version, string buildHint = "windows", string[]? files = null,
      params string[] packages) {
    string build = BuildOf(version);
    Games.Installed = GameHost.Describe(build, buildHint);
    foreach (string file in files ?? []) {
      AddFile(file, "server");
    }

    AddFile(".lip/state.json", $$"""
        { "format": 4, "side": "server", "platform": "{{Platform}}",
          "game": { "build": "{{build}}", "build_hint": "{{buildHint}}" },
          "packages": [ {{string.Join(", ", packages)}} ] }
        """);
  }

  public void AddLegacyGame(string version, string buildHint = "windows", string[]? files = null,
      params string[] packages) {
    Games.Installed = GameHost.Describe(BuildOf(version), buildHint);
    string variant = buildHint == "linux" ? "linux" : "";
    foreach (string file in files ?? []) {
      AddFile(file, "server");
    }

    string game = $$"""
        { "manifest": {
            "format": 4, "id": "github.com/LiteLDev/bds", "version": "{{version}}",
            "variants": { "{{variant}}": [ { "side": "server", "platform": "{{Platform}}" } ] } },
          "variant": "{{variant}}", "explicit": true,
          "ref": "github.com/LiteLDev/bds{{(variant == "" ? "" : "#" + variant)}}@{{version}}",
          "files": {{JsonSerializer.Serialize(files ?? [])}} }
        """;
    AddFile(".lip/state.json", $$"""
        { "format": 4, "side": "server", "platform": "{{Platform}}",
          "packages": [ {{string.Join(", ", [game, .. packages])}} ] }
        """);
  }

  public string? RecordedGame() {
    if (!Fs.File.Exists(Path(".lip/state.json"))) {
      return null;
    }

    JsonNode state = JsonNode.Parse(Fs.File.ReadAllText(Path(".lip/state.json")))!;
    if (state["game"]?["build"] is JsonNode build) {
      return (string?)build;
    }

    return state["packages"]?.AsArray()
        .Where(p => string.Equals(
            (string?)p?["manifest"]?["id"], "github.com/LiteLDev/bds",
            StringComparison.OrdinalIgnoreCase))
        .Select(p => (string?)p!["manifest"]!["version"])
        .FirstOrDefault();
  }

  public string AddPackage(string directory, string id, string deps) {
    AddFile(
        $"{directory}/lip.toml",
        WorkspaceHarness.LipToml(id, "1.0.0", $$""" "deps": {{deps}} """));
    return $"./{directory}";
  }

  private sealed class RecordingReporter(List<string> messages) : IReporter {
    public void Info(string message) => messages.Add(message);
    public void Success(string message) => messages.Add(message);
    public void Warning(string message) => messages.Add(message);
    public void Error(string message) => messages.Add(message);
    public void Progress(Progress record) { }
  }
}

/// A command runner of the host that runs no command: the packages of the tests have no hooks.
internal sealed class NoCommands : ICommandRunner {
  public Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> env,
      IReporter output,
      CancellationToken cancellationToken) =>
      throw new InvalidOperationException($"The test runs no command: {command}");
}

/// The game provider and the confirmer of a host (Host.IGameProvider, Host.IConfirmer) that
/// record what the SDK asks them.
internal sealed class GameHost(System.IO.Abstractions.IFileSystem fs, string root)
    : IGameProvider, IConfirmer {
  public GameVersion? Installed { get; set; }

  public bool ConfirmGame { get; set; }

  public List<string> GameQuestions { get; } = [];

  public List<(string Install, bool InTransaction)> Installs { get; } = [];

  public static GameVersion Describe(string build, string buildHint) {
    GameVersionNames names = Lip.Sdk.Versions.GameVersions.ParseGame(build)
        ?? throw new ArgumentException($"{build} is no build of the game.", nameof(build));
    return new GameVersion(build, names.Release, names.Patch, buildHint);
  }

  public Task<GameVersion?> InstalledAsync(string workspace, CancellationToken cancellationToken) =>
      Task.FromResult(Installed);

  public Task InstallAsync(
      string workspace,
      GameVersion version,
      string build,
      IReporter progress,
      CancellationToken cancellationToken) {
    Installs.Add((
        $"{version.Build} {build}".TrimEnd(),
        fs.File.Exists(fs.Path.Join(root, ".lip", "journal"))));
    Installed = version;
    return Task.CompletedTask;
  }

  public Task<bool> ConfirmHooksAsync(
      IReadOnlyList<HookConfirmation> packages, CancellationToken cancellationToken) =>
      Task.FromResult(true);

  public Task<bool> ConfirmGameAsync(
      GameVersion? current, GameVersion wanted, CancellationToken cancellationToken) {
    GameQuestions.Add($"{current?.Build ?? "none"} -> {wanted.Build} {wanted.BuildHint}".TrimEnd());
    return Task.FromResult(ConfirmGame);
  }
}

internal sealed class TestAcceptanceClient(AcceptanceWorkspace ws) {
  public async Task<Lip.Sdk.Mcmod.OperationResult> Install(
      IEnumerable<string> packages,
      bool dryRun = false,
      CancellationToken cancellationToken = default,
      bool acceptEula = false,
      bool confirmed = false,
      bool noHooks = false,
      bool assumeYes = false,
      bool noDependencies = false) {
    _ = (acceptEula, confirmed, assumeYes);
    await ws.Engine.InstallAsync(
        [.. packages],
        new Lip.Sdk.Engine.OperationOptions(dryRun, noHooks, noDependencies),
        cancellationToken);
    return Lip.Sdk.Mcmod.OperationResult.Changed;
  }

  public Task Update(
      IEnumerable<string> packages,
      bool dryRun = false,
      CancellationToken cancellationToken = default) =>
      ws.Engine.UpdateAsync(
          [.. packages],
          new Lip.Sdk.Engine.OperationOptions(dryRun),
          cancellationToken);

  public Task Uninstall(
      IEnumerable<string> packages,
      bool dryRun = false,
      CancellationToken cancellationToken = default,
      bool confirmed = false,
      bool assumeYes = false,
      bool noDependencies = false) {
    _ = (confirmed, assumeYes);
    return ws.Engine.UninstallAsync(
        [.. packages],
        new Lip.Sdk.Engine.OperationOptions(dryRun, NoDependencies: noDependencies),
        cancellationToken);
  }

  public async Task<Lip.Sdk.Mcmod.OperationResult> Setup(
      Lip.Sdk.Mcmod.SetupRequest request,
      bool dryRun = false,
      CancellationToken cancellationToken = default,
      bool acceptEula = false) {
    _ = acceptEula;
    await ws.Engine.SetupAsync(
        new Lip.Sdk.Engine.SetupRequest(
            request.Game?.ToString(),
            request.Build == Lip.Sdk.Mcmod.GameBuild.Linux ? "linux" : "windows",
            request.Loader,
            request.LoaderVersion?.ToString(),
            []),
        new Lip.Sdk.Engine.OperationOptions(dryRun),
        cancellationToken);
    return Lip.Sdk.Mcmod.OperationResult.Changed;
  }

  public async Task<IReadOnlyList<Semver.SemVersion>> PackageVersions(string id) =>
      await ws.Engine.CreateService().PackageVersions(id);

  public async Task<string> ExportModpack(
      Lip.Sdk.Modpack.ModpackOptions options, string? file, bool dryRun) {
    Lip.Sdk.PackageFile.LockFile? lockFile =
        await new Lip.Sdk.PackageFile.LockStore(ws.Fs).Load(ws.Root);
    Lip.Sdk.Modpack.InternalModpackPlan plan =
        Lip.Sdk.Modpack.ModpackExport.Plan(ws.Fs, ws.Root, lockFile, options);
    string path = ws.Fs.Path.GetFullPath(
        ws.Fs.Path.Combine(ws.Root, file ?? plan.DefaultFileName));
    if (!dryRun) {
      await Lip.Sdk.Modpack.ModpackExport.WriteAsync(ws.Fs, ws.Root, plan, path);
    }

    return path;
  }
}
