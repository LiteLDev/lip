using Lip.Cli.Tui;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.Tools;
using Lip.Cli.Tui.Pages.Workspaces;
using Lip.Cli.Tui.Widgets;

namespace Lip.Cli.Tests.Tui.Screenshots.Scenarios;

/// Modpacks in the interface, as the pages of the documentation show them: Export modpack… of
/// the Tools page, and Import modpack… of the Workspace page.
public sealed class ModpackShots(ShotRun run) {
  private static string Downloads { get; } = World.PathOf(@"D:\downloads");
  private static string Servers { get; } = World.PathOf(@"D:\servers");

  [ShotTheory]
  [ClassData(typeof(AllLanguages))]
  public async Task Export(Language language) {
    using Shot shot = run.Start(Worlds.Survival(language, height: 30, configurable: true));
    TuiHarness tui = shot.Tui;
    await tui.GoTo(PageId.Tools);
    await tui.WaitFor(ToolsText.Missing);
    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitFor(ToolsText.ExportAbout);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {ToolsText.ExportTitle} ─");
    await tui.WaitFor($"[ {ToolsText.SaveAs} ]");
    await shot.Capture(
        "tools-24-export",
        Note.Callout(
            1, At.Text(ToolsText.NoWorlds),
            shot.T(
                "The name and version of the modpack, and whether it shares the worlds.",
                "整合包的名称和版本，以及是否包含世界。", "整合包的名稱和版本，以及是否包含世界。"),
            Side.Right),
        Note.Callout(
            2, At.Text(ToolsText.Shares),
            shot.T(
                "What the modpack holds.", "整合包包含的内容。", "整合包包含的內容。"),
            Side.Right),
        Note.Keys("Enter"));

    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {ToolsText.SaveTitle} ─");
    await tui.WaitUntilGone(PathPickerText.Reading);
    await tui.WaitFor($"{PathPickerText.FileName}  ");
    await shot.Capture(
        "tools-25-export-save",
        Note.Box(At.Text(PathPickerText.FileName + "  ")),
        Note.Keys("Tab", "Enter"));
  }

  [ShotTheory]
  [ClassData(typeof(AllLanguages))]
  public async Task Import(Language language) {
    World world = Worlds.Survival(language, height: 22);
    world.Fs.AddFile(Path.Join(Downloads, "survival-1.0.0.mcmodpack"), new("modpack"));
    using Shot shot = run.Start(world);
    TuiHarness tui = shot.Tui;
    await tui.WaitFor(Worlds.Skyblock);

    tui.Press(ConsoleKey.Home);
    tui.Press(ConsoleKey.UpArrow);
    await tui.Settle();
    await shot.Capture(
        "workspaces-19-import-row", Note.Box(At.Row(WorkspacesText.ImportModpack)),
        Note.Keys("Enter"));

    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {WorkspacesText.ImportTitle} ─");
    await TypeInBar(tui, Path.Join(Downloads, "survival-1.0.0.mcmodpack"));
    await tui.WaitFor($"─ {WorkspacesText.ImportFolderTitle} ─");
    await tui.WaitUntilGone(PathPickerText.Reading);
    await tui.WaitFor($"{PathPickerText.Folder}  {Servers}");
    await shot.Capture(
        "workspaces-20-import-folder",
        Note.Box(At.Button(PathPickerText.NewFolder)),
        Note.Keys("Tab", "→", "Enter"));
  }

  /// In a path picker: types a path in its bar, and presses Enter.
  private static async Task TypeInBar(TuiHarness tui, string path) {
    await tui.WaitFor($"[ {CommonText.Cancel} ]");
    await tui.WaitUntilGone(PathPickerText.Reading);
    tui.Press(ConsoleKey.Tab, modifiers: ConsoleModifiers.Shift);
    await tui.WaitFor($"Enter {PathPickerText.HintGo.Text}");
    tui.Press(ConsoleKey.Backspace, 200);
    tui.Type(path);
    tui.Press(ConsoleKey.Enter);
  }
}
