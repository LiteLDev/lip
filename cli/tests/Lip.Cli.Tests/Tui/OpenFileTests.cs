using System.IO.Abstractions.TestingHelpers;
using Lip.Cli.Daemon;
using Lip.Cli.Tui;
using Lip.Cli.Tui.Pages.GetMods;
using Lip.Cli.Tui.Pages.Workspaces;
using Lip.Cli.Workspaces;

namespace Lip.Cli.Tests.Tui;

/// The interface started by lip --open for a file (protocol/lip-uri.7.scd, "Opening a file"): it
/// adds no workspace, asks before it installs anything, and has a modpack file add a workspace.
public sealed class OpenFileTests {
  private static readonly string Server =
      OperatingSystem.IsWindows() ? @"C:\servers\alpha" : "/servers/alpha";

  private static readonly string Downloads =
      OperatingSystem.IsWindows() ? @"C:\downloads" : "/downloads";

  private static readonly string ListPath = Path.Join(
      OperatingSystem.IsWindows() ? @"C:\state" : "/state", WorkspaceList.FileName);

  private static MockFileSystem Files() {
    MockFileSystem fs = new(new Dictionary<string, MockFileData>(), TuiHarness.DefaultRoot);
    fs.AddFile(Path.Join(Server, ".lip", "state.json"), new MockFileData(TuiHarness.StateWithGame));
    fs.AddFile(ListPath, new MockFileData(System.Text.Json.JsonSerializer.Serialize(new[] { Server })));
    fs.AddFile(Path.Join(Downloads, "Castle.mcworld"), new MockFileData("world"));
    fs.AddFile(Path.Join(Downloads, "survival.mcmodpack"), new MockFileData("modpack"));
    return fs;
  }

  [Theory]
  [InlineData(new[] { "--open", "a.mcpack" }, true)]
  [InlineData(new[] { "--open" }, false)]
  [InlineData(new[] { "--open", "a", "b" }, false)]
  [InlineData(new[] { "install", "--open" }, false)]
  public void IsOpenFile_IsTheOptionWithOneFile(string[] arguments, bool expected) {
    Assert.Equal(expected, DaemonEntry.IsOpenFile(arguments));
    Assert.Equal(
        expected, DaemonEntry.RunsInterface(arguments, inputRedirected: false, outputRedirected: false));
  }

  [Fact]
  public async Task ContentFile_AsksBeforeInstalling_AndAddsNoWorkspace() {
    string file = Path.Join(Downloads, "Castle.mcworld");
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions {
      FileSystem = Files(),
      OpenFile = file,
    });

    await tui.WaitFor(LinkText.FileTitle);
    Assert.Contains(file, tui.Screen);
    Assert.Contains(Server, tui.Screen);
    Assert.Equal([Server], tui.Workspaces.Read());
    Assert.Equal(Server, await tui.Invoke(() => tui.Context.Workspace));

    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntilGone(LinkText.FileTitle);
    Assert.Equal([Server], tui.Workspaces.Read());
  }

  [Fact]
  public async Task ModpackFile_AsksForTheFolderOnly_AndEscAddsNothing() {
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions {
      FileSystem = Files(),
      OpenFile = Path.Join(Downloads, "survival.mcmodpack"),
    });

    await tui.WaitFor($"─ {WorkspacesText.ImportFolderTitle} ─");
    Assert.Equal(PageId.Workspace, await tui.Invoke(() => tui.Context.CurrentPage));
    Assert.DoesNotContain($"─ {WorkspacesText.ImportTitle} ─", tui.Screen);

    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntilGone($"─ {WorkspacesText.ImportFolderTitle} ─");
    await tui.Settle();
    Assert.DoesNotContain($"─ {WorkspacesText.ImportTitle} ─", tui.Screen);
    Assert.Equal([Server], tui.Workspaces.Read());
  }
}
