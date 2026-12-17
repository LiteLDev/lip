using System.IO.Abstractions.TestingHelpers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.PublicApi;
using Lip.Sdk.Tests.Mcmod;
using Lip.Sdk.Versions;
using Moq;

namespace Lip.Sdk.Tests.Acceptance;

/// A workspace of the server on a MockFileSystem, used only through the public API of the SDK
/// (LipClient.Create) with a host of its own (Host.HostServices): a game provider and a
/// confirmer that record what they are asked (GameHost), and a command runner that runs nothing.
/// The messages to the user are recorded.
internal sealed class AcceptanceWorkspace {
  public AcceptanceWorkspace() {
    Root = OperatingSystem.IsWindows() ? @"C:\ws" : "/ws";
    Fs = new MockFileSystem(new Dictionary<string, MockFileData>(), currentDirectory: Root);
    Fs.AddDirectory(Root);
    Ui.Setup(u => u.PrintInfo(It.IsAny<string>()))
        .Callback((string message) => Messages.Add(message))
        .Returns(Task.CompletedTask);
    Ui.Setup(u => u.PrintSuccess(It.IsAny<string>()))
        .Callback((string message) => Messages.Add(message))
        .Returns(Task.CompletedTask);
    Ui.Setup(u => u.PrintWarning(It.IsAny<string>()))
        .Callback((string message) => Messages.Add(message))
        .Returns(Task.CompletedTask);
    Ui.Setup(u => u.PrintError(It.IsAny<string>()))
        .Callback((string message) => Messages.Add(message))
        .Returns(Task.CompletedTask);
    Ui.Setup(u => u.RunWithProgress(It.IsAny<string>(), It.IsAny<Func<IProgress<double>, Task>>()))
        .Returns((string _, Func<IProgress<double>, Task> action) =>
            action(new Progress<double>()));
    Ui.Setup(u => u.Ask(It.IsAny<string>()))
        .ThrowsAsync(new CannotAskException("The test asks nothing."));
    Games = new GameHost(Fs, Root);
    Client = LipClient.Create(Fs, Ui.Object, new HostServices(new NoCommands()) {
      GameProvider = Games,
      Confirmer = Games,
    });
  }

  /// The game provider and the confirmer of the host.
  public GameHost Games { get; }

  public string Root { get; }

  public MockFileSystem Fs { get; }

  public Mock<IUserInteraction> Ui { get; } = new();

  /// What the SDK told the user, in order.
  public List<string> Messages { get; } = [];

  public LipClient Client { get; }

  /// The absolute path of a workspace-relative '/'-separated path.
  public string Path(string relative) =>
      Fs.Path.Combine([Root, .. relative.Split('/', StringSplitOptions.RemoveEmptyEntries)]);

  public void AddFile(string relative, string content) =>
      Fs.AddFile(Path(relative), new MockFileData(content));

  private const string Platform = WorkspaceHarness.Platform;

  /// The build of the game that AddGame installs for a version a.b.c: its build a.b.c.d of the
  /// real builds list (conformance/server/bds-versions.json).
  public static string BuildOf(string version) => version switch {
    "1.21.0" => "1.21.0.03",
    "1.21.130" => "1.21.130.4",
    "1.26.60" => "1.26.60.6",
    _ => version + ".1",
  };

  /// Makes the workspace have the game of the version, of the build that the hint names
  /// ("windows" or "linux"): the host reports it (Games), and the state file records it as
  /// prot/state.json.5.scd defines (game {build, build_hint}), with the given packages, JSON
  /// objects of the state file. files are files of the game that the host placed.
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

  /// The same, with the state file of a released lip, which recorded the game as a package of
  /// github.com/LiteLDev/bds owning the files of the game; the state file of the alignment reads
  /// it as the game (prot/lip-compatibility.7.scd).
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

  /// The build of the game that the state file records (game.build), or the version of the
  /// package of github.com/LiteLDev/bds of a released lip; null when it records none.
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

  /// A package in a directory of the workspace whose entry for the server has the given deps,
  /// a JSON object; returns the package argument that names it.
  public string AddPackage(string directory, string id, string deps) {
    AddFile(
        $"{directory}/lip.toml",
        WorkspaceHarness.LipToml(id, "1.0.0", $$""" "deps": {{deps}} """));
    return $"./{directory}";
  }
}

/// A command runner of the host that runs no command: the packages of the tests have no hooks.
internal sealed class NoCommands : ICommandRunner {
  public Task<int> RunAsync(
      string directory,
      string command,
      IReadOnlyDictionary<string, string> environment,
      Stream? output,
      CancellationToken cancellationToken) =>
      throw new InvalidOperationException($"The test runs no command: {command}");
}

/// The game provider and the confirmer of a host (Host.IGameProvider, Host.IConfirmer) that
/// record what the SDK asks them. The game installed is Installed; InstallAsync replaces it.
/// ConfirmGameAsync answers ConfirmGame; ConfirmHooksAsync, yes.
internal sealed class GameHost(System.IO.Abstractions.IFileSystem fs, string root)
    : IGameProvider, IConfirmer {
  /// The game that the host reports, or null.
  public GameVersion? Installed { get; set; }

  /// Whether the host lets an operation install or change the game.
  public bool ConfirmGame { get; set; }

  /// Each question about the game: "<current build, or none> -> <wanted build> <hint>".
  public List<string> GameQuestions { get; } = [];

  /// Each install: "<build> <hint>", and whether the journal of the workspace (journal(5))
  /// existed then, which it does only inside a transaction.
  public List<(string Install, bool InTransaction)> Installs { get; } = [];

  /// The game of a build, as the host reports it.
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
      IProgress<Progress>? progress,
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
