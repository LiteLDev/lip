using System.IO.Abstractions.TestingHelpers;
using Lip.Cli.Modules.Catalog;
using Lip.Cli.Servers;
using Lip.Cli.Tui;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.GetMods;
using Lip.Cli.Tui.Pages.Mods;
using Lip.Cli.Tui.Pages.Server;
using Lip.Cli.Tui.Pages.Settings;
using Lip.Cli.Tui.Pages.Workspace;
using Lip.Cli.Tui.Pages.Workspaces;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk.Internal.Infrastructure;
using Lip.Sdk.Internal.Mcmod;
using ConfigKeys = Lip.Cli.Host.ConfigKeys;
using Scope = Lip.Cli.Host.Scope;

namespace Lip.Cli.Tests.Tui;

/// What leads from one page of the interface to another, with the pages of lip, driven only
/// by the arrow keys, Enter, Esc, Tab and text.
public sealed class FlowTests {
  private const string Proxy = "https://proxy.test/";

  // A catalogue of one mod for a server.
  private const string Index = """
      { "mods": [ {
        "id": "github.com/acme/Alpha", "name": "Alpha", "owner": "acme",
        "description": "An economy core", "tags": ["money"], "side": ["server"],
        "platform": ["win-x64"], "stars": 7, "updated": "2026-11-01T00:00:00Z"
      } ] }
      """;

  private const string Detail = """
      { "id": "github.com/acme/Alpha", "latest": {"variant": "", "version": "1.2.0"},
        "versions": [ {"version": "1.2.0"} ] }
      """;

  private static string Catalog(string url) =>
      url == ModCatalogClient.BaseUrl + "index.json" ? Index : Detail;

  /// A file system whose working directory has a game when game is set, and nothing otherwise.
  private static MockFileSystem Workspace(bool game) {
    MockFileSystem fs = new(new Dictionary<string, MockFileData>(), TuiHarness.DefaultRoot);
    if (game) {
      fs.AddFile(
          Path.Join(TuiHarness.DefaultRoot, ".lip", "state.json"),
          new MockFileData(TuiHarness.StateWithGame));
    }

    return fs;
  }

  /// The interface with the pages of lip, as on a system that is not Linux on x64, a
  /// catalogue of one mod, and a fake server setup.
  private static TuiHarness Start(
      out Func<FakeServerSetup> setup,
      bool game,
      Language language = Language.En,
      Func<string?, CancellationToken, Task<string?>>? probe = null) {
    FakeServerSetup? fake = null;
    TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions {
      Language = language,
      FileSystem = Workspace(game),
      Pages = ServerSetupTests.Pages(linux: false),
      Catalog = Catalog,
      ProbeGithub = probe,
      ServerSetup = harness => fake = new FakeServerSetup(harness),
    });
    setup = () => fake!;
    return tui;
  }

  private static Task<PageId> Page(TuiHarness tui) => tui.Invoke(() => tui.Context.CurrentPage);

  /// Waits until the page is shown with the focus in its content area.
  private static Task Shown(TuiHarness tui, PageId page) =>
      tui.WaitUntil(
          () => tui.Context.CurrentPage == page && tui.Context.ContentFocused, $"the page {page}");

  /// The bottom bar.
  private static string LastRow(TuiHarness tui) => tui.Screen.Split('\n')[^1];

  [Fact]
  public async Task Workspace_ThenServer_SetsUpTheServer_InTraditionalChinese() {
    using TuiHarness tui = Start(out Func<FakeServerSetup> setup, game: false, Language.ZhHant);
    // The Workspace page says that the workspace has no server yet.
    await tui.WaitFor(WorkspaceText.NotSetUp);
    Assert.Contains(WorkspaceText.NotInstalled, tui.Screen);

    // Act: to the Server page, whose button sets up the server.
    await tui.GoTo(PageId.Server);
    await tui.WaitFor(ServerText.NoServer);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {SetupText.GameVersion} ─");
    tui.Snapshot("flow-workspace-set-up");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {SetupText.Loader} ─");
    // "No loader" is selected at first: LeviLamina 1.1.0, the newest, is two rows above.
    tui.Press(ConsoleKey.UpArrow, 2);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"[ {CommonText.Apply} ] [ {CommonText.Cancel} ]");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(GameSetup.EulaUrl);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor("✓ " + CommonText.Done);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone("✓ " + CommonText.Done);

    // Assert: the server was set up in the workspace, and the Server page is shown.
    lock (setup().Calls) {
      Assert.Equal(
          [
            "1.21.50 Windows True 1.1.0 dryRun=True acceptEula=False",
            "1.21.50 Windows True 1.1.0 dryRun=False acceptEula=True",
          ],
          setup().Calls);
    }

    await Shown(tui, PageId.Server);
    Assert.Equal([tui.Root], tui.Workspaces.Read());
    tui.Snapshot("flow-workspace-set-up-done");

    // Back on the Workspace page, which reads the workspace again.
    await tui.GoTo(PageId.Workspace);
    await tui.WaitFor("● " + tui.Root);
  }

  [Theory]
  [InlineData(Language.ZhHans)]
  [InlineData(Language.ZhHant)]
  public async Task Workspace_ImportModpack_SetsUpANewWorkspace_ThatModsAndServerShow(
      Language language) {
    string downloads = OperatingSystem.IsWindows() ? @"C:\downloads" : "/downloads";
    string zip = Path.Join(downloads, "整合包.zip");
    string folder = Path.Join(
        OperatingSystem.IsWindows() ? @"C:\servers" : "/servers", "生存");
    MockFileSystem fs = Workspace(game: false);
    Modpacks modpacks = new(fs, zip);
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions {
      Language = language,
      FileSystem = fs,
      Pages = ServerSetupTests.Pages(linux: false),
      Catalog = Catalog,
      CreateClient = modpacks.Client,
    });
    await tui.WaitFor("● " + tui.Root);

    // Act: Import modpack…, right above the list; the modpack; a new folder; the plan; the
    // license.
    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitFor(WorkspacesText.ImportModpackDetail);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {WorkspacesText.ImportTitle} ─");
    await Modpacks.TypeInBar(tui, tui.Root, zip);
    await tui.WaitFor($"─ {WorkspacesText.ImportFolderTitle} ─");
    await Modpacks.TypeInBar(tui, Path.GetDirectoryName(tui.Root)!, folder);
    await tui.WaitFor($"[ {CommonText.Apply} ] [ {CommonText.Cancel} ]");
    Assert.Contains(WorkspacesText.ImportOperation("整合包.zip"), tui.Screen);
    tui.Snapshot("flow-import-plan");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"[ {CommonText.Accept} ]");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor("✓ " + CommonText.Done);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone("✓ " + CommonText.Done);

    // Assert: the new folder is a workspace of the list, selected, with the game of the
    // modpack, which the Workspace page and the Mods page show.
    Assert.Equal([tui.Root, folder], tui.Workspaces.Read());
    Assert.Equal(folder, await tui.Invoke(() => tui.Context.Workspace));
    await tui.WaitFor("● " + folder);
    await tui.WaitFor($"{Modpacks.Game} · Windows");
    tui.Snapshot("flow-import-done");
    await tui.GoTo(PageId.Mods);
    await tui.WaitFor(Modpacks.Pack);
    tui.Snapshot("flow-import-mods");
  }

  [Fact]
  public async Task Workspace_IsTheFirstPage_AndTheTopBarTakesNoFocus() {
    using TuiHarness tui = Start(out Func<FakeServerSetup> setup, game: true);
    await tui.WaitFor("1.21.0 · Windows");
    Assert.Equal(PageId.Workspace, await Page(tui));
    Assert.True(await tui.Invoke(() => tui.Context.ContentFocused));
    await tui.WaitFor("● " + tui.Root);

    // ↑ from the first page of the sidebar goes round to the last page, not to the top bar.
    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntil(() => !tui.Context.ContentFocused, "the sidebar");
    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitUntil(() => tui.Context.CurrentPage == PageId.Settings, "the last page");
    Assert.Equal(Theme.Muted, await tui.StyleOf(tui.Root));
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitUntil(() => tui.Context.CurrentPage == PageId.Workspace, "the first page");
    Assert.Empty(setup().Calls);
  }

  [Fact]
  public async Task Server_StartsTheServer_AndTheWorkspacePageSaysItRuns() {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "The server of the test is cmd.exe.");
    string root = TestClients.CmdWorkspace();
    ServerSessions servers = new();
    try {
      System.IO.Abstractions.FileSystem fs = new();
      using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions {
        CreateClient = (interaction, hookOutput, _) =>
            TestClients.CmdClient(fs, interaction, hookOutput, root),
        Servers = servers,
      });
      await tui.GoTo(PageId.Server);
      await tui.WaitFor($"[ {ServerText.Start} ]");

      // Act: Enter on the button that starts the server.
      tui.Press(ConsoleKey.Enter);

      await tui.WaitFor($"[ {ServerText.Stop} ]");
      await tui.WaitFor(_ => LastRow(tui).Contains("Enter Send"), "the input line");
      tui.Type("echo from flow");
      tui.Press(ConsoleKey.Enter);
      await tui.WaitFor("> echo from flow");
      tui.Snapshot("flow-server-start");

      // The Workspace page says that the server runs, and since when.
      await tui.GoTo(PageId.Workspace);
      await tui.WaitFor($"● {CommonText.ServerRunning} · 00:");
      await tui.GoTo(PageId.Server);
      await tui.WaitFor(_ => LastRow(tui).Contains("Enter Send"), "the input line");
      tui.Type("exit 0");
      tui.Press(ConsoleKey.Enter);
      await tui.WaitFor("○ " + ServerText.ExitedWith(0));
    }
    finally {
      TestClients.Remove(root, servers);
    }
  }

  [Fact]
  public async Task Workspace_GithubUseAProxy_AsksForItOnTheSettingsPage_AndSavesIt_InSimplifiedChinese() {
    // GitHub is reached through the proxy only.
    Func<string?, CancellationToken, Task<string?>> probe = (proxy, _) => Task.FromResult<string?>(
        !string.IsNullOrEmpty(proxy) && proxy.StartsWith(Proxy, StringComparison.Ordinal)
            ? null
            : "GitHub answered with the HTTP status 503.");
    using TuiHarness tui = Start(out _, game: false, Language.ZhHans, probe);
    await tui.WaitFor(WorkspaceText.GithubTitle);

    // Act: "Use a proxy" is selected: Enter, the URL, Enter.
    await tui.WaitFor(WorkspaceText.GithubProxyDetail);
    tui.Snapshot("flow-github-question");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(SettingsText.ProxyPlaceholder);
    Assert.Equal(PageId.Settings, await Page(tui));
    Assert.Contains($"─ {SettingsText.GithubProxy} ─", tui.Screen);
    Assert.DoesNotContain(WorkspaceText.GithubQuestion, tui.Screen);
    tui.Snapshot("flow-github-proxy-prompt");
    tui.Type(Proxy);
    tui.Press(ConsoleKey.Enter);

    // Assert: tested, saved, and shown in the row of the proxy, which is the selected one.
    await tui.WaitFor(CommonText.Saved);
    Assert.Equal(Proxy, await tui.Config.GetAsync(Scope.User, ConfigKeys.GithubProxy, TestContext.Current.CancellationToken));
    await Shown(tui, PageId.Settings);
    await tui.WaitFor(SettingsText.GithubProxyDetail);
    Assert.Matches($@"{SettingsText.GithubProxy}\s+{Proxy}", tui.Screen);

    // The question does not come back.
    await tui.Settle();
    await Task.Delay(700, TestContext.Current.CancellationToken);
    await tui.Settle();
    Assert.DoesNotContain(WorkspaceText.GithubTitle, tui.Screen);
    Assert.True(await tui.Invoke(() => tui.Context.Idle));
  }

  [Fact]
  public async Task Mods_SetUpServer_StartsTheSetupOfTheServerPage() {
    using TuiHarness tui = Start(out _, game: false);
    await tui.GoTo(PageId.Mods);
    await tui.WaitFor(CommonText.NoMods);
    await tui.WaitFor(CommonText.SetUpServer);

    // Act: the first action row of a workspace without a game.
    tui.Press(ConsoleKey.Enter);

    await tui.WaitFor($"─ {SetupText.GameVersion} ─");
    Assert.Equal(PageId.Server, await Page(tui));
    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntilGone($"─ {SetupText.GameVersion} ─");
    await Shown(tui, PageId.Server);
  }

  [Fact]
  public async Task Mods_GetMods_OpensTheCatalogue() {
    using TuiHarness tui = Start(out _, game: true);
    await tui.GoTo(PageId.Mods);
    await tui.WaitFor(CommonText.NoMods);
    await tui.WaitFor(ModsText.InstallFromSourceDetail);

    // Act: the action row below "Install from source…" of a workspace without mods.
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(ModsText.GetModsDetail);
    tui.Press(ConsoleKey.Enter);

    await Shown(tui, PageId.GetMods);
    await tui.WaitFor("Alpha · acme");
    await tui.WaitFor(_ => LastRow(tui).Contains("Enter Actions"), "the mods");
  }

  [Fact]
  public async Task Server_SetUpServer_StartsTheSetup_AndEscGoesBackAStepAtATime() {
    using TuiHarness tui = Start(out _, game: false);
    await tui.GoTo(PageId.Server);
    await tui.WaitFor(ServerText.NoServer);
    Assert.Contains($"[ {CommonText.SetUpServer} ]", tui.Screen);

    tui.Press(ConsoleKey.Enter);

    await tui.WaitFor($"─ {SetupText.GameVersion} ─");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {SetupText.Loader} ─");

    // Esc goes back one step at a time, and out of the first one to the page.
    tui.Press(ConsoleKey.Escape);
    await tui.WaitFor($"─ {SetupText.GameVersion} ─");
    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntilGone($"─ {SetupText.GameVersion} ─");
    await Shown(tui, PageId.Server);
    Assert.Contains($"[ {CommonText.SetUpServer} ]", tui.Screen);
  }

  [Fact]
  public async Task Config_WithoutMods_OpensTheCatalogue() {
    using TuiHarness tui = Start(out _, game: true);
    await tui.GoToConfigMods();
    await tui.WaitFor(Lip.Cli.Tui.Pages.ModConfig.ModConfigText.NoMods);
    Assert.Contains($"{CommonText.GetMods}…", tui.Screen);

    tui.Press(ConsoleKey.Enter);

    await Shown(tui, PageId.GetMods);
    await tui.WaitFor("Alpha · acme");
    await tui.WaitFor(_ => LastRow(tui).Contains("Enter Actions"), "the mods");
  }
}
