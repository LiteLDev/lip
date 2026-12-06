using System.IO.Abstractions.TestingHelpers;
using System.Text.RegularExpressions;
using Lip.Cli.Tui;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.Server;
using Lip.Cli.Tui.Pages.Workspace;
using Lip.Cli.Tui.Pages.Workspaces;
using Lip.Cli.Tui.Widgets;
using Lip.Cli.Workspaces;
using Lip.Core.Infrastructure;
using Lip.Core.PublicApi;
using Lip.Core.Services;
using Moq;
using TuiContext = Lip.Cli.Tui.AppContext;

namespace Lip.Cli.Tests.Tui;

/// The Workspace page of the interface, driven by the keys of a fake terminal.
public sealed class WorkspacePageTests {
  /// A lock file with a game, a loader, a mod that the user installed and one of its
  /// dependencies.
  private const string StateWithMods = """
      { "format": 4, "side": "server", "platform": "win-x64", "packages": [
        { "manifest": { "format": 4, "id": "github.com/LiteLDev/bds", "version": "1.21.0",
            "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "", "explicit": true, "ref": "github.com/LiteLDev/bds@1.21.0",
          "files": [] },
        { "manifest": { "format": 4, "id": "github.com/LiteLDev/LeviLamina", "version": "1.1.0",
            "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "", "explicit": true, "ref": "github.com/LiteLDev/LeviLamina@1.1.0",
          "files": [] },
        { "manifest": { "format": 4, "id": "github.com/acme/lib", "version": "0.3.0",
            "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } },
          "variant": "", "explicit": false, "ref": "github.com/acme/lib@0.3.0",
          "files": [] },
        { "manifest": { "format": 4, "id": "github.com/acme/alpha", "version": "2.0.0",
            "variants": { "": [ { "side": "server", "platform": "win-x64",
              "deps": { "github.com/acme/lib": "0.3.0" } } ] } },
          "variant": "", "explicit": true, "ref": "github.com/acme/alpha@2.0.0",
          "files": [] } ] }
      """;

  private static readonly string Root = TuiHarness.DefaultRoot;
  private static readonly string Alpha = Server("alpha");
  private static readonly string Gone = Server("gone");

  private static string Server(string name) =>
      OperatingSystem.IsWindows() ? @"C:\servers\" + name : "/servers/" + name;

  /// A page that stands for one of another unit: it shows the requests it gets.
  private sealed class OtherPage(TuiContext context, PageId id) : Page(context) {
    private string _request = "none";

    /// Whether the page has unsaved changes, which the user is asked to discard.
    public bool Dirty { get; set; }

    public override string Title => id.ToString();

    public override bool CanLeave => !Dirty;

    public override void ConfirmLeave(Action leave) =>
        Context.Confirm(
            CommonText.UnsavedTitle, "Discard the changes?", CommonText.Discard, () => {
              Dirty = false;
              leave();
            });

    public override void Draw(ScreenBuffer screen, Rect area, bool focused) =>
        screen.Write(area.X, area.Y, $"page {id}, request {_request}");

    public override void OnRequest(string request) => _request = request;
  }

  /// The Workspace page among pages that only show what they are asked.
  private static IReadOnlyList<PageEntry> Pages(Dictionary<PageId, OtherPage>? created = null) => [
    new(PageId.Workspace, "⌂", context => new WorkspacePage(context)),
    .. new[] { PageId.Server, PageId.GetMods, PageId.Mods, PageId.Settings }.Select(
        id => new PageEntry(id, "•", context => {
          OtherPage page = new(context, id);
          created?.Add(id, page);
          return page;
        })),
  ];

  /// A file system whose working directory has the lock file, and whose workspace list names
  /// the working directory and the given workspaces. Alpha exists, with the mods; Gone does not.
  private static MockFileSystem Files(string? state = null, params string[] listed) {
    MockFileSystem fs = new(new Dictionary<string, MockFileData>(), Root);
    fs.AddDirectory(Root);
    if (state is not null) {
      fs.AddFile(Path.Join(Root, ".lip", "state.json"), new MockFileData(state));
    }

    fs.AddFile(Path.Join(Alpha, ".lip", "state.json"), new MockFileData(StateWithMods));
    string[] list = [Root, .. listed];
    fs.AddFile(
        Path.Join(OperatingSystem.IsWindows() ? @"C:\state" : "/state", WorkspaceList.FileName),
        new MockFileData(System.Text.Json.JsonSerializer.Serialize(list)));
    return fs;
  }

  /// A reachability check that gets the status once release completes, and counts its requests.
  private sealed class Probe(int status, Task? release = null) {
    public int Requests;

    public GithubProbe Check => new(async (_, _) => {
      Interlocked.Increment(ref Requests);
      if (release is not null) {
        await release;
      }

      return status;
    });
  }

  private static TuiHarness Start(
      string? state = null,
      Language language = Language.En,
      Probe? probe = null,
      MockFileSystem? fs = null,
      int width = 120,
      int height = 36,
      Dictionary<PageId, OtherPage>? pages = null) =>
      TuiHarness.Start(new TuiHarnessOptions {
        Language = language,
        Width = width,
        Height = height,
        FileSystem = fs ?? Files(state),
        GithubProbe = probe?.Check,
        Pages = Pages(pages),
      });

  /// Waits until the information of the workspace that has the focus is read: no value is "…".
  private static Task Read(TuiHarness tui) =>
      tui.WaitFor(screen => !Regex.IsMatch(screen, @"\s…\s"), "the information");

  /// The bottom bar.
  private static string LastRow(TuiHarness tui) => tui.Screen.Split('\n')[^1];

  /// The first row of the screen: the top bar.
  private static string TopBar(TuiHarness tui) => tui.Screen.Split('\n')[0];

  /// In the folder browser, which shows the folder at shown: goes to a path typed in its bar,
  /// and chooses that folder once it is shown.
  private static async Task ChooseFolder(TuiHarness tui, string shown, string path) {
    await tui.WaitFor($"[ {CommonText.Cancel} ]");
    await tui.WaitUntilGone(PathPickerText.Reading);
    tui.Press(ConsoleKey.Tab, modifiers: ConsoleModifiers.Shift);
    await tui.WaitFor($"Enter {PathPickerText.HintGo.Text}");
    tui.Press(ConsoleKey.Backspace, shown.Length);
    tui.Type(path);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"{PathPickerText.Folder}  {path}");
    await tui.WaitUntilGone(PathPickerText.Reading);
    tui.Press(ConsoleKey.Tab);
    await tui.Settle();
    tui.Press(ConsoleKey.Enter);
  }

  [Theory]
  [InlineData(Language.En, "Workspace")]
  [InlineData(Language.ZhHans, "工作区")]
  [InlineData(Language.ZhHant, "工作區")]
  public async Task Page_IsTheFirstOfTheSidebar_AndShowsItsTitle(Language language, string title) {
    using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions { Language = language });

    await tui.GoTo(PageId.Workspace);

    Assert.Equal(title, tui.Text(() => WorkspaceText.Title));
    Assert.Equal(PageId.Workspace, PageRegistry.All[0].Id);
    Assert.Equal("⌂", PageRegistry.All[0].Icon);
    Assert.Contains($"─ {title} ─", tui.Screen);
  }

  [Fact]
  public async Task Start_FocusesTheList_OnTheSelectedWorkspace_BesideWhatItHas() {
    MockFileSystem fs = Files(StateWithMods);
    fs.AddFile(Path.Join(Root, "lip.toml"), new MockFileData("format = 4\n"));
    fs.AddFile(
        Path.Join(Root, "server.properties"),
        new MockFileData("level-name=Survival\ngamemode=creative\nserver-port=19140\n"));
    await new ConfigService(fs, Mock.Of<IUserInteraction>())
        .Set(ConfigService.RestartKey, ConfigService.RestartOnFailure, workspace: true);
    using TuiHarness tui = Start(fs: fs);

    await tui.WaitFor("LeviLamina 1.1.0");
    await Read(tui);

    string screen = tui.Screen;
    Assert.True(await tui.Invoke(() => tui.Context.ContentFocused));
    Assert.Contains($"─ {WorkspaceText.List} ─", screen);
    Assert.Contains($"─ {WorkspaceText.Details} ─", screen);
    Assert.Contains(WorkspacesText.AddFolder, screen);
    Assert.Contains("● " + Root, screen);
    Assert.Matches($@"{WorkspaceText.Path}\s+{Regex.Escape(Root)}", screen);
    Assert.Matches($@"{WorkspaceText.Game}\s+1\.21\.0 · Windows", screen);
    // The dependency is not counted as a mod of the user, but as a dependency.
    Assert.Matches($@"{WorkspaceText.Mods}\s+1\b", screen);
    Assert.Matches($@"{WorkspaceText.Dependencies}\s+1\b", screen);
    Assert.Matches($@"{WorkspaceText.Server}\s+○ {CommonText.ServerStopped}", screen);
    Assert.Matches($@"{WorkspaceText.AutoRestart}\s+{WorkspaceText.On}", screen);
    Assert.Matches($@"{WorkspaceText.World}\s+Survival", screen);
    Assert.Matches($@"{WorkspaceText.GameMode}\s+creative", screen);
    Assert.Matches($@"{WorkspaceText.Port}\s+19140", screen);
    Assert.Matches($@"lip\.toml\s+{WorkspaceText.Present}", screen);
    Assert.DoesNotContain(WorkspaceText.NotSetUp, screen);
    Assert.Contains(
        $"↑↓ {CommonText.HintMove.Text}  Enter {CommonText.HintActions.Text}"
            + $"  Tab {CommonText.HintNext.Text}",
        LastRow(tui));
    tui.Snapshot("workspace-info");
  }

  [Fact]
  public async Task Info_OfAWorkspaceWithoutAServer_SaysThatTheServerPageSetsItUp() {
    using TuiHarness tui = Start();
    await tui.WaitFor(WorkspaceText.NotSetUp);
    await Read(tui);

    Assert.Matches($@"{WorkspaceText.Game}\s+{WorkspaceText.NotInstalled}", tui.Screen);
    Assert.Matches($@"{WorkspaceText.Loader}\s+{WorkspaceText.None}", tui.Screen);
    Assert.Matches($@"{WorkspaceText.AutoRestart}\s+{WorkspaceText.Off}", tui.Screen);
    Assert.Matches($@"{WorkspaceText.World}\s+—", tui.Screen);
    Assert.Matches($@"lip\.toml\s+{WorkspaceText.Absent}", tui.Screen);

    // A server set up by other means, such as lip in a terminal, is read again while shown.
    tui.Fs.AddFile(
        Path.Join(Root, ".lip", "state.json"), new MockFileData(TuiHarness.StateWithGame));
    await tui.WaitFor("1.21.0 · Windows");
    Assert.DoesNotContain(WorkspaceText.NotSetUp, tui.Screen);
  }

  [Fact]
  public async Task Info_KnowsTheGameOfTheLinuxBuild() {
    // The identity of that game has a variant, and it is still the game, not a mod.
    string state = TuiHarness.StateWithGame
        .Replace("\"variant\": \"\"", "\"variant\": \"linux\"")
        .Replace("\"variants\": { \"\":", "\"variants\": { \"linux\":")
        .Replace("bds@", "bds#linux@");
    using TuiHarness tui = Start(state);

    await tui.WaitFor("1.21.0 · Linux");

    Assert.Matches($@"{WorkspaceText.Mods}\s+0\b", tui.Screen);
  }

  [Fact]
  public async Task Info_OfAStateFileThatCannotBeRead_SaysSo() {
    using TuiHarness tui = Start("not a state file");

    await tui.WaitFor(WorkspaceText.Unreadable);

    Assert.DoesNotContain(WorkspaceText.NotInstalled, tui.Screen);
    Assert.Contains(CommonText.ServerStopped, tui.Screen);
  }

  [Fact]
  public async Task Info_FollowsTheFocus_AndReadsAnotherWorkspaceWithItsOwnClient() {
    using TuiHarness tui = Start(fs: Files(null, Alpha, Gone));
    await tui.WaitFor(WorkspaceText.NotSetUp);

    tui.Press(ConsoleKey.DownArrow);

    await tui.WaitFor("LeviLamina 1.1.0");
    Assert.Matches($@"{WorkspaceText.Path}\s+{Regex.Escape(Alpha)}", tui.Screen);
    Assert.DoesNotContain(WorkspaceText.NotSetUp, tui.Screen);
    Assert.Contains(Alpha, tui.ClientWorkspaces);
    // Nothing else was selected.
    Assert.Equal(Root, await tui.Invoke(() => tui.Context.Workspace));
    Assert.Contains(Root, TopBar(tui));
    tui.Snapshot("workspace-other");

    // A workspace whose directory is missing says so, in the list and beside it.
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(WorkspacesText.MissingDetail);
    Assert.Contains(
        tui.Screen.Split('\n'),
        l => l.Contains("  " + Gone) && l.Contains(WorkspacesText.Missing));

    // Up from the first workspace, to the action, which says what it does.
    tui.Press(ConsoleKey.UpArrow, 3);
    await tui.WaitFor(_ => LastRow(tui).Contains($"Enter {CommonText.HintSelect.Text}"), "the action");
    Assert.Contains(
        $"↑↓ {CommonText.HintMove.Text}  Enter {CommonText.HintSelect.Text}", LastRow(tui));
  }

  [Fact]
  public async Task Info_SaysThatTheServerOfAWorkspaceRunsElsewhere() {
    using TuiHarness tui = Start(fs: Files(null, Alpha), language: Language.ZhHans);
    await tui.WaitFor(WorkspaceText.NotSetUp);
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor("LeviLamina 1.1.0");

    await tui.SetServerRunning(true, Alpha);

    await tui.WaitFor(screen => screen.Split('\n').Any(
        l => l.Contains(Alpha) && l.Contains(WorkspacesText.ServerRunning)));
    await tui.WaitFor($"● {CommonText.ServerRunning}  ");
    tui.Snapshot("workspace-running");
    await tui.SetServerRunning(false, Alpha);
    await tui.WaitUntilGone(WorkspacesText.ServerRunning);
  }

  [Fact]
  public async Task Menu_Switch_SelectsTheWorkspace_AndThePageStays() {
    using TuiHarness tui = Start(fs: Files(null, Alpha));
    await tui.WaitFor(WorkspaceText.NotSetUp);

    tui.Press(ConsoleKey.DownArrow);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(WorkspacesText.Remove);
    Assert.Contains("─ alpha ─", tui.Screen);
    Assert.Contains(WorkspacesText.Switch, tui.Screen);
    tui.Snapshot("workspace-menu");
    tui.Press(ConsoleKey.Enter);

    await tui.WaitUntil(
        () => WorkspaceList.PathComparer.Equals(tui.Context.Workspace, Alpha), "the workspace");
    await tui.WaitFor("● " + Alpha);
    Assert.DoesNotContain("● " + Root, tui.Screen);
    await tui.WaitFor(_ => TopBar(tui).Contains(Alpha), "the top bar");
    await tui.WaitFor("LeviLamina 1.1.0");
    Assert.Equal(PageId.Workspace, await tui.Invoke(() => tui.Context.CurrentPage));
    Assert.True(await tui.Invoke(() => tui.Context.ContentFocused));
  }

  [Fact]
  public async Task Enter_OnTheSelectedWorkspace_OpensNothing() {
    using TuiHarness tui = Start(fs: Files(null, Alpha));
    await tui.WaitFor(WorkspaceText.NotSetUp);

    tui.Press(ConsoleKey.Enter);
    await tui.Settle();

    Assert.DoesNotContain(WorkspacesText.Remove, tui.Screen);
    Assert.True(await tui.Invoke(() => tui.Context.Idle));
    Assert.Equal(Root, await tui.Invoke(() => tui.Context.Workspace));
  }

  [Fact]
  public async Task Menu_OfAMissingWorkspace_OffersOnlyToRemoveIt_AndRemoveChangesNoFile() {
    using TuiHarness tui = Start(fs: Files(null, Gone, Alpha));
    await tui.WaitFor(Gone);

    tui.Press(ConsoleKey.DownArrow);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(WorkspacesText.Remove);
    Assert.DoesNotContain(WorkspacesText.Switch, tui.Screen);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(WorkspacesText.RemoveQuestion);
    tui.Press(ConsoleKey.Enter);

    await tui.WaitFor(WorkspacesText.Removed);
    await tui.WaitUntilGone(Gone);
    Assert.Equal([Root, Alpha], tui.Workspaces.Read());

    // Another one that exists: removed from the list, its files are left alone.
    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor("LeviLamina 1.1.0");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(WorkspacesText.Remove);
    tui.Press(ConsoleKey.DownArrow);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(WorkspacesText.RemoveQuestion);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone(Alpha);
    Assert.Equal([Root], tui.Workspaces.Read());
    Assert.True(tui.Fs.File.Exists(Path.Join(Alpha, ".lip", "state.json")));
    Assert.Equal(Root, await tui.Invoke(() => tui.Context.Workspace));
  }

  [Fact]
  public async Task AddFolder_SelectsTheFolder_AndTheListGoesToIt() {
    using TuiHarness tui = Start();
    await tui.WaitFor("● " + Root);

    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitFor(_ => LastRow(tui).Contains($"Enter {CommonText.HintSelect.Text}"), "the action");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {WorkspacesText.AddTitle} ─");
    await ChooseFolder(tui, Root, Alpha);

    await tui.WaitUntilGone($"[ {CommonText.Cancel} ]");
    await tui.WaitUntil(
        () => WorkspaceList.PathComparer.Equals(tui.Context.Workspace, Alpha), "the workspace");
    Assert.Equal([Root, Alpha], tui.Workspaces.Read());
    await tui.WaitFor("● " + Alpha);
    await tui.WaitFor("LeviLamina 1.1.0");
    Assert.Equal(PageId.Workspace, await tui.Invoke(() => tui.Context.CurrentPage));
  }

  [Fact]
  public async Task AddFolder_WhenTheListIsNotWritten_SaysWhy() {
    using TuiHarness tui = Start();
    await tui.WaitFor("● " + Root);
    tui.Press(ConsoleKey.UpArrow);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {WorkspacesText.AddTitle} ─");
    tui.Fs.File.SetAttributes(tui.WorkspaceListPath, FileAttributes.ReadOnly);

    await ChooseFolder(tui, Root, Alpha);

    await tui.WaitFor(CommonText.WorkspaceListUnwritable);
    Assert.Equal(Root, await tui.Invoke(() => tui.Context.Workspace));
  }

  [Fact]
  public async Task List_FollowsWhatAnotherInterfaceAdds_AndAWorkspaceSelectedElsewhere() {
    using TuiHarness tui = Start();
    await tui.WaitFor("● " + Root);

    tui.Workspaces.Add(Alpha);
    await tui.WaitFor(Alpha);
    Assert.DoesNotContain("LeviLamina", tui.Screen);

    // Selected by other means, such as the workspace picker: the focus goes to it.
    string? error = null;
    Assert.True(await tui.Invoke(() => tui.Context.AddWorkspace(Alpha, out error)), error);
    await tui.WaitFor("● " + Alpha);
    await tui.WaitFor("LeviLamina 1.1.0");
  }

  [Fact]
  public async Task Tab_GoesRoundTheListTheInformationAndTheSidebar() {
    using TuiHarness tui = Start(StateWithMods);
    await tui.WaitFor("LeviLamina 1.1.0");
    Assert.Contains($"Enter {CommonText.HintActions.Text}", LastRow(tui));

    // To the information, whose box then stands out.
    tui.Press(ConsoleKey.Tab);
    await tui.WaitFor(_ => !LastRow(tui).Contains(CommonText.HintActions.Text), "the information");
    Assert.True(await tui.Invoke(() => tui.Context.ContentFocused));
    Assert.Equal(
        Theme.Accent, await tui.StyleOf(WorkspaceText.Details));

    // On to the sidebar, and back to the information with Shift+Tab.
    tui.Press(ConsoleKey.Tab);
    await tui.WaitUntil(() => !tui.Context.ContentFocused, "the sidebar");
    tui.Press(ConsoleKey.Tab, modifiers: ConsoleModifiers.Shift);
    await tui.WaitUntil(() => tui.Context.ContentFocused, "the page");
    Assert.DoesNotContain(CommonText.HintActions.Text, LastRow(tui));

    // ← goes back to the list, and → to the information again.
    tui.Press(ConsoleKey.LeftArrow);
    await tui.WaitFor(_ => LastRow(tui).Contains(CommonText.HintActions.Text), "the list");
    tui.Press(ConsoleKey.RightArrow);
    await tui.WaitFor(_ => !LastRow(tui).Contains(CommonText.HintActions.Text), "the information");
  }

  [Theory]
  [InlineData(Language.En)]
  [InlineData(Language.ZhHans)]
  [InlineData(Language.ZhHant)]
  public async Task Narrow_ShowsOnlyThePaneThatHasTheFocus(Language language) {
    using TuiHarness tui = Start(StateWithMods, language, width: 60, height: 16);
    await tui.WaitFor("● " + Root);

    // The list, and below it what is said of the workspace that has the focus.
    Assert.Contains(WorkspacesText.AddFolder, tui.Screen);
    Assert.Contains(WorkspacesText.CurrentDetail, tui.Screen);
    Assert.DoesNotContain(WorkspaceText.Dependencies, tui.Screen);
    tui.Snapshot("workspace-narrow-list");

    tui.Press(ConsoleKey.Tab);
    await tui.WaitFor("LeviLamina 1.1.0");
    Assert.Contains(WorkspaceText.Dependencies, tui.Screen);
    Assert.DoesNotContain(WorkspacesText.AddFolder, tui.Screen);
    tui.Snapshot("workspace-narrow-info");
  }

  [Theory]
  [InlineData(Language.En, 120, 36)]
  [InlineData(Language.ZhHans, 120, 36)]
  [InlineData(Language.ZhHant, 120, 36)]
  [InlineData(Language.En, 60, 16)]
  [InlineData(Language.ZhHans, 60, 16)]
  [InlineData(Language.ZhHant, 60, 16)]
  public async Task Page_FitsInEveryLanguageAndSize_AfterTheGithubQuestion(
      Language language, int width, int height) {
    using TuiHarness tui = Start(
        language: language, probe: new Probe(503), fs: Files(StateWithMods, Alpha, Gone),
        width: width, height: height);
    string direct = language switch {
      Language.ZhHans => "直接连接",
      Language.ZhHant => "直接連線",
      _ => "Connect directly",
    };

    // The GitHub question, answered with the arrows and Enter.
    await tui.WaitFor(WorkspaceText.GithubTitle);
    await tui.WaitFor(direct);
    await tui.WaitFor(WorkspaceText.GithubProxyDetail);
    tui.Snapshot("workspace-github");
    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitFor(WorkspaceText.GithubLaterDetail);
    tui.Snapshot("workspace-github-later");
    tui.Press(ConsoleKey.DownArrow, 2);
    await tui.WaitFor(WorkspaceText.GithubDirectDetail);
    tui.Snapshot("workspace-github-direct");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor(WorkspaceText.GithubDirectSaved);
    Assert.Equal("", await tui.Config.Get(ConfigService.GithubProxyKey));

    // The list, the information, and the rows of a workspace that is missing.
    await tui.WaitFor(WorkspacesText.Missing);
    AssertFits(tui);
    tui.Snapshot("workspace-list");
    tui.Press(ConsoleKey.Tab);
    await tui.WaitFor("LeviLamina 1.1.0");
    await Read(tui);
    AssertFits(tui);
    tui.Snapshot("workspace-info-focused");
    tui.Press(ConsoleKey.LeftArrow);
    tui.Press(ConsoleKey.DownArrow, 2);
    await tui.WaitFor(WorkspacesText.MissingDetail);
    AssertFits(tui);
    tui.Press(ConsoleKey.UpArrow, 3);
    await tui.WaitFor(WorkspacesText.AddFolder);
    AssertFits(tui);

    // The sidebar has the focus: the page is narrower on a small terminal.
    tui.Press(ConsoleKey.Escape);
    await tui.Settle();
    AssertFits(tui);
    tui.Snapshot("workspace-sidebar");
  }

  /// No row of the screen is cut by the right edge of the content box: each ends with the
  /// border, or is one of the two bars.
  private static void AssertFits(TuiHarness tui) {
    string[] rows = tui.Screen.Split('\n');
    Assert.All(rows[1..^1], row => Assert.Matches("[│┐┘]$", row));
  }

  [Fact]
  public async Task Github_Reached_AsksNothing() {
    Probe probe = new(200);
    using TuiHarness tui = Start(probe: probe);
    await tui.WaitFor("● " + Root);
    await tui.WaitFor(_ => Volatile.Read(ref probe.Requests) == 1, "the check");

    await Ticks(tui);

    Assert.DoesNotContain(WorkspaceText.GithubTitle, tui.Screen);
    Assert.True(await tui.Invoke(() => tui.Context.Idle));
  }

  [Theory]
  [InlineData("")]
  [InlineData("https://proxy.example/")]
  public async Task Github_WithAConfiguredProxy_IsNotChecked(string proxy) {
    MockFileSystem fs = Files();
    await new ConfigService(fs, Mock.Of<IUserInteraction>())
        .Set(ConfigService.GithubProxyKey, proxy);
    Probe probe = new(503);
    using TuiHarness tui = Start(probe: probe, fs: fs);
    await tui.WaitFor("● " + Root);

    await Ticks(tui);

    Assert.Equal(0, Volatile.Read(ref probe.Requests));
    Assert.DoesNotContain(WorkspaceText.GithubTitle, tui.Screen);
  }

  [Fact]
  public async Task Github_NotReached_PreselectsAProxy_SoThatEnterAloneLeadsToIt() {
    using TuiHarness tui = Start(probe: new Probe(503), language: Language.ZhHant);
    await tui.WaitFor(WorkspaceText.GithubTitle);

    // The answer that a user who does not reach GitHub needs is the selected one.
    await tui.WaitFor(WorkspaceText.GithubProxyDetail);
    Assert.DoesNotContain(WorkspaceText.GithubLaterDetail, tui.Screen);

    tui.Press(ConsoleKey.Enter);

    await tui.WaitFor($"page Settings, request {PageRequest.GithubProxy}");
    Assert.Null(await tui.Config.Get(ConfigService.GithubProxyKey));
  }

  [Fact]
  public async Task Github_NotReached_Later_ChangesNothing_AndIsAskedOnce() {
    Probe probe = new(503);
    using TuiHarness tui = Start(probe: probe);
    await tui.WaitFor(WorkspaceText.GithubTitle);

    // The question says why, and offers the three answers.
    Assert.Contains("503", tui.Screen);
    Assert.Contains(WorkspaceText.GithubProxy, tui.Screen);
    Assert.Contains(CommonText.ConnectDirectly, tui.Screen);
    Assert.Contains(CommonText.Later, tui.Screen);
    Assert.Null(await tui.Config.Get(ConfigService.GithubProxyKey));

    // ↑ from the first answer goes round to the last one, "later".
    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitFor(WorkspaceText.GithubLaterDetail);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone(WorkspaceText.GithubTitle);
    await Ticks(tui);

    Assert.DoesNotContain(WorkspaceText.GithubTitle, tui.Screen);
    Assert.Null(await tui.Config.Get(ConfigService.GithubProxyKey));
    Assert.Equal(1, Volatile.Read(ref probe.Requests));
    Assert.Equal(PageId.Workspace, await tui.Invoke(() => tui.Context.CurrentPage));
  }

  [Fact]
  public async Task Github_NotReached_Esc_AnswersLater() {
    using TuiHarness tui = Start(probe: new Probe(503));
    await tui.WaitFor(WorkspaceText.GithubTitle);

    tui.Press(ConsoleKey.Escape);
    await tui.WaitUntilGone(WorkspaceText.GithubTitle);
    await Ticks(tui);

    Assert.Null(await tui.Config.Get(ConfigService.GithubProxyKey));
    Assert.True(await tui.Invoke(() => tui.Context.ContentFocused));
    Assert.Contains("● " + Root, tui.Screen);
  }

  [Fact]
  public async Task Github_NotReached_Direct_SetsTheProxyToTheEmptyString() {
    using TuiHarness tui = Start(probe: new Probe(503));
    await tui.WaitFor(WorkspaceText.GithubTitle);

    tui.Press(ConsoleKey.DownArrow);
    await tui.WaitFor(WorkspaceText.GithubDirectDetail);
    tui.Press(ConsoleKey.Enter);

    await tui.WaitFor(WorkspaceText.GithubDirectSaved);
    Assert.Equal("", await tui.Config.Get(ConfigService.GithubProxyKey));
    Assert.DoesNotContain(WorkspaceText.GithubTitle, tui.Screen);
    Assert.True(await tui.Invoke(() => tui.Context.Idle));
  }

  [Fact]
  public async Task Github_NotReached_Proxy_HandsOverToTheSettingsPage() {
    using TuiHarness tui = Start(probe: new Probe(503));
    await tui.WaitFor(WorkspaceText.GithubTitle);

    await tui.WaitFor(WorkspaceText.GithubProxyDetail);
    tui.Press(ConsoleKey.Enter);

    await tui.WaitFor($"page Settings, request {PageRequest.GithubProxy}");
    await Ticks(tui);
    Assert.DoesNotContain(WorkspaceText.GithubTitle, tui.Screen);
    Assert.Null(await tui.Config.Get(ConfigService.GithubProxyKey));
  }

  [Fact]
  public async Task Github_Proxy_IsAskedAgain_WhenAPageWithUnsavedChangesKeepsTheUser() {
    TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Dictionary<PageId, OtherPage> pages = [];
    using TuiHarness tui = Start(probe: new Probe(503, release.Task), pages: pages);
    await tui.GoTo(PageId.Mods);
    await tui.Invoke(() => pages[PageId.Mods].Dirty = true);
    release.SetResult();
    await tui.WaitFor(WorkspaceText.GithubTitle);

    // The user asks for a proxy, and then stays on the page with the changes.
    await tui.WaitFor(WorkspaceText.GithubProxyDetail);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor("Discard the changes?");
    tui.Press(ConsoleKey.Escape);

    // The question is not lost: this time the user discards the changes.
    await tui.WaitFor(WorkspaceText.GithubTitle);
    Assert.Contains("page Mods", tui.Screen);
    await tui.WaitFor(WorkspaceText.GithubProxyDetail);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor("Discard the changes?");
    tui.Press(ConsoleKey.Enter);

    await tui.WaitFor($"page Settings, request {PageRequest.GithubProxy}");
    await Ticks(tui);
    Assert.DoesNotContain(WorkspaceText.GithubTitle, tui.Screen);
  }

  [Fact]
  public async Task Github_NotReached_WaitsUntilNoOtherQuestionIsOpen() {
    TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Probe probe = new(503, release.Task);
    using TuiHarness tui = Start(probe: probe);
    await tui.WaitFor("● " + Root);
    tui.Interrupt();
    await tui.WaitFor(CommonText.QuitQuestion);

    // The check fails while the interface asks whether to quit.
    release.SetResult();
    await Ticks(tui);
    Assert.DoesNotContain(WorkspaceText.GithubTitle, tui.Screen);
    Assert.Contains(CommonText.QuitQuestion, tui.Screen);

    tui.Press(ConsoleKey.Escape);

    await tui.WaitFor(WorkspaceText.GithubTitle);
    Assert.DoesNotContain(CommonText.QuitQuestion, tui.Screen);
  }

  /// Waits for more than a tick of the interface, in which the Workspace page would have asked.
  private static async Task Ticks(TuiHarness tui) {
    await tui.Settle();
    await Task.Delay(700, TestContext.Current.CancellationToken);
    await tui.Settle();
  }
}
