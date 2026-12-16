using System.IO.Abstractions.TestingHelpers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.PublicApi;
using Lip.Sdk.Tests.Mcmod;
using Moq;

namespace Lip.Sdk.Tests.Acceptance;

/// A workspace of the server on a MockFileSystem, used only through the public API of the SDK
/// (LipClient.Create), whose messages to the user are recorded.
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
    Client = LipClient.Create(Fs, Ui.Object);
  }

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

  /// Records in the state file the game of the version, of the build that the hint names
  /// ("" or "windows" for Windows, "linux"), owning the given files, and the packages given as
  /// JSON objects of the state file, as a workspace that a released lip set up has them: the game
  /// as a package of github.com/LiteLDev/bds, which the state file of the alignment reads as the
  /// game (prot/state.json.5.scd).
  public void AddGame(string version, string buildHint = "", string[]? files = null,
      params string[] packages) {
    string variant = buildHint == "linux" ? "linux" : "";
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

  /// The version or build of the game that the state file records, as the record of the game
  /// (game.build) or as a released lip records it (a package of github.com/LiteLDev/bds); null
  /// when it records none.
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
