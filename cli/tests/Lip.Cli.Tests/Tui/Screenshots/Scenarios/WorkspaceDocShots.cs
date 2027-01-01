using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.Settings;
using Lip.Cli.Tui.Pages.Workspace;
using Lip.Sdk.Internal.Infrastructure;

namespace Lip.Cli.Tests.Tui.Screenshots.Scenarios;

/// The Workspace page, for content/lip/pages/interface/ of liteldev.github.io: other workspaces of
/// the list that WorkspaceShots does not show, and the question about GitHub with each of its
/// answers.
public sealed class WorkspaceDocShots(ShotRun run) {
  /// A check of GitHub that fails as a network that does not reach it fails.
  private static Func<string?, CancellationToken, Task<string?>> Unreachable =>
      (_, _) => Task.FromResult<string?>(
          "A connection attempt failed because the connected party did not properly respond"
          + " after a period of time. (github.com:443)");

  [ShotTheory]
  [ClassData(typeof(AllLanguages))]
  public async Task OtherWorkspaces(Language language) {
    using Shot shot = run.Start(Worlds.Survival(language, height: 20));
    TuiHarness tui = shot.Tui;
    await tui.WaitFor("LeviLamina " + World.LoaderVersion);

    // Another workspace: what it holds is read without selecting it.
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor("LeviLamina 26.51.9");
    await shot.Capture(
        "workspace-03-other",
        Note.Callout(
            1, At.Row(Worlds.Creative),
            shot.T(
                "The workspace with the focus. Enter offers to switch to it.",
                "焦点所在的工作区。按 Enter 可切换到它。", "焦點所在的工作區。按 Enter 可切換到它。")),
        Note.Callout(
            2, At.Text(WorkspaceText.Game).To(At.Text(WorkspaceText.Manifest)),
            shot.T(
                "What it holds. The selected workspace stays the same.",
                "它里面有什么。当前工作区不会改变。", "它裡面有什麼。目前的工作區不會改變。"),
            Side.Right),
        Note.Keys("↓"));

    // A folder without a server.
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(WorkspaceText.NotInstalled);
    await shot.Capture(
        "workspace-04-no-server", Note.Box(At.Text(WorkspaceText.NotInstalled)), Note.Keys("↓"));

    // Tab gives the details the focus.
    tui.Press(ConsoleKey.UpArrow, 2);
    tui.Press(ConsoleKey.Tab);
    await tui.WaitFor("LeviLamina " + World.LoaderVersion);
    await shot.Capture(
        "workspace-05-details", Note.Focus(At.Panel(WorkspaceText.Details)), Note.Keys("Tab"));
  }

  [ShotTheory]
  [ClassData(typeof(AllLanguages))]
  public async Task Github(Language language) {
    World world = Worlds.Survival(language, height: 20);
    world.ProbeGithub = Unreachable;
    using Shot shot = run.Start(world);
    TuiHarness tui = shot.Tui;
    await tui.WaitFor(WorkspaceText.GithubQuestion);

    await shot.Capture(
        "workspace-07-github",
        Note.Callout(
            1, At.Text("Could not connect to GitHub"),
            shot.T(
                "Why lip did not reach GitHub.", "lip 连不上 GitHub 的原因。",
                "lip 連不上 GitHub 的原因。")),
        Note.Callout(
            2, At.Row(WorkspaceText.GithubProxy).To(At.Row(CommonText.Later)),
            shot.T(
                "The three answers. The first is highlighted.", "三种回答，默认高亮第一个。",
                "三種回答，預設反白第一個。")),
        Note.Callout(
            3, At.Text(WorkspaceText.GithubProxyDetail),
            shot.T(
                "What the highlighted answer does.", "高亮的回答会做什么。", "反白的回答會做什麼。")),
        Note.Keys("↑", "↓", "Enter"));

    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(WorkspaceText.GithubDirectDetail);
    await shot.Capture(
        "workspace-08-github-direct",
        Note.Focus(At.Panel(WorkspaceText.GithubTitle)),
        Note.Box(At.Row(CommonText.ConnectDirectly)),
        Note.Box(At.Text(WorkspaceText.GithubDirectDetail)),
        Note.Keys("↓", "Enter"));

    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(WorkspaceText.GithubLaterDetail);
    await shot.Capture(
        "workspace-09-github-later",
        Note.Focus(At.Panel(WorkspaceText.GithubTitle)),
        Note.Box(At.Row(CommonText.Later)),
        Note.Box(At.Text(WorkspaceText.GithubLaterDetail)),
        Note.Keys("↓", "↓", "Enter"));

    // Connect directly: saved, and said in the bottom line.
    tui.Press(ConsoleKey.UpArrow);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(WorkspaceText.GithubDirectSaved);
    // The page is no longer behind the question: it shows what the workspace has.
    await tui.WaitFor("LeviLamina " + World.LoaderVersion);
    await shot.Capture(
        "workspace-10-github-direct-saved",
        Note.Arrow(
            At.Text(WorkspaceText.GithubDirectSaved),
            shot.T("Saved: lip does not ask again", "已保存：lip 不会再问", "已儲存：lip 不會再問"),
            Side.Bottom));
  }

  [ShotTheory]
  [ClassData(typeof(AllLanguages))]
  public async Task GithubProxy(Language language) {
    World world = Worlds.Survival(language, height: 20);
    world.ProbeGithub = Unreachable;
    using Shot shot = run.Start(world);
    TuiHarness tui = shot.Tui;
    await tui.WaitFor(WorkspaceText.GithubQuestion);

    // Use a proxy: the Settings page asks for its URL.
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(SettingsText.ProxyUrl);
    tui.Type("https://proxy.example.com/");
    await tui.WaitFor("https://proxy.example.com/");
    await shot.Capture(
        "workspace-11-github-proxy",
        Note.Focus(At.Panel(SettingsText.GithubProxy)),
        Note.Arrow(
            At.Text($"─ {SettingsText.Title} ─"),
            shot.T("lip went to the Settings page", "lip 跳到了“设置”页面", "lip 跳到了「設定」頁面"),
            Side.Top),
        Note.Keys("Enter"));
  }
}
