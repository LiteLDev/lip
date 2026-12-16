using System.IO.Abstractions.TestingHelpers;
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

  /// Records the game of the version in the state file, installed with no file, as a workspace
  /// that lip set up has it (prot/state.json.5.scd).
  public void AddGame(string version) => AddFile(".lip/state.json", $$"""
      { "format": 4, "side": "server", "platform": "{{Platform}}", "packages": [ {
        "manifest": {
          "format": 4, "id": "github.com/LiteLDev/bds", "version": "{{version}}",
          "variants": { "": [ { "side": "server", "platform": "{{Platform}}" } ] } },
        "variant": "", "explicit": true, "ref": "github.com/LiteLDev/bds@{{version}}",
        "files": [] } ] }
      """);

  /// A package in a directory of the workspace whose entry for the server has the given deps,
  /// a JSON object; returns the package argument that names it.
  public string AddPackage(string directory, string id, string deps) {
    AddFile(
        $"{directory}/lip.toml",
        WorkspaceHarness.LipToml(id, "1.0.0", $$""" "deps": {{deps}} """));
    return $"./{directory}";
  }
}
