using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.Workspace;
using Lip.Cli.Tui.Pages.Workspaces;

namespace Lip.Cli.Tests.Tui.Screenshots.Scenarios;

/// The Workspace page, and the interface on a small terminal.
public sealed class WorkspaceShots(ShotRun run) {
  [ShotTheory]
  [ClassData(typeof(AllLanguages))]
  public async Task Empty(Language language) {
    using Shot shot = run.Start(Worlds.Empty(language, height: 22));
    await shot.Tui.WaitFor(WorkspaceText.NotInstalled);

    await shot.Capture(
        "workspace-01-empty",
        Note.Callout(
            1, At.Text($"─ {WorkspaceText.Title} ─"),
            shot.T(
                "The page that is shown. The sidebar at the left lists every page.",
                "当前显示的页面。左侧的侧边栏列出所有页面。",
                "目前顯示的頁面。左側的側邊欄列出所有頁面。"),
            Side.Right),
        Note.Callout(
            2, At.Text("● " + shot.World.Workspace),
            shot.T(
                "The selected workspace: every page works on it.",
                "当前工作区：所有页面都针对它操作。", "目前的工作區：所有頁面都針對它操作。")),
        Note.Callout(
            3, At.Text(WorkspaceText.NotInstalled),
            shot.T(
                "What this folder holds: no server yet.", "这个文件夹里有什么：还没有服务器。",
                "這個資料夾裡有什麼：還沒有伺服器。")),
        Note.Callout(
            4, At.Text("Esc " + CommonText.HintBack.Text),
            shot.T(
                "The keys that work now.", "当前可用的按键。", "目前可用的按鍵。"),
            Side.Right));
  }

  [ShotTheory]
  [ClassData(typeof(AllLanguages))]
  public async Task Survival(Language language) {
    using Shot shot = run.Start(Worlds.Survival(language, height: 22));
    await shot.Tui.WaitFor("LeviLamina " + World.LoaderVersion);
    await shot.Tui.SetServerRunning(true);
    await shot.Tui.WaitFor(WorkspacesText.ServerRunning);

    await shot.Capture(
        "workspace-02-survival",
        Note.Callout(
            1, At.Row(WorkspacesText.AddFolder),
            shot.T(
                "Add a folder, or a new one, to the list.",
                "把文件夹（或新建的文件夹）加入列表。", "把資料夾（或新建的資料夾）加入清單。")),
        Note.Callout(
            2, At.Text(WorkspaceText.Game).To(At.Text(WorkspaceText.Manifest)),
            shot.T(
                "What the workspace with the focus holds.", "焦点所在工作区里有什么。",
                "焦點所在工作區裡有什麼。"),
            Side.Right));
  }

  [ShotTheory]
  [ClassData(typeof(AllLanguages))]
  public async Task Narrow(Language language) {
    using Shot shot = run.Start(Worlds.Survival(language, 60, 16));
    await shot.Tui.WaitFor("● " + shot.World.Workspace);

    await shot.Capture("narrow-01-workspace");

    // Tab shows what the workspace holds in place of the list.
    shot.Tui.Press(ConsoleKey.Tab);
    await shot.Tui.WaitFor("LeviLamina " + World.LoaderVersion);
    await shot.Capture("narrow-02-workspace-details", Note.Keys("Tab"));

    // Esc goes to the sidebar, which shows the names of the pages while it has the focus.
    shot.Tui.Press(ConsoleKey.Escape);
    await shot.Tui.WaitUntil(() => !shot.Tui.Context.ContentFocused, "the sidebar");
    await shot.Capture("narrow-03-sidebar", Note.Keys("Esc"));
  }
}
