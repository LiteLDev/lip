using System.IO.Abstractions.TestingHelpers;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Lip.Cli.Host;
using Lip.Cli.Infrastructure;
using Lip.Cli.Tests.Infrastructure;
using Lip.Cli.Tui;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.Server;
using Lip.Cli.Tui.Pages.Workspace;
using Lip.Cli.Tui.Pages.Workspaces;
using Lip.Cli.Tui.Widgets;
using Lip.Cli.Workspaces;
using Lip.Sdk.Config;
using Lip.Sdk.Host;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.Services;
using Moq;
using GameSetup = Lip.Cli.Host.GameSetup;
using IUserInteraction = Lip.Cli.Infrastructure.IUserInteraction;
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

    public Func<string?, CancellationToken, Task<string?>> Check => async (_, _) => {
      Interlocked.Increment(ref Requests);
      if (release is not null) {
        await release;
      }

      return status is >= 200 and < 400
          ? null
          : $"GitHub answered with the HTTP status {status}.";
    };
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
        ProbeGithub = probe?.Check,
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
    TestEnvironment env = new();
    SdkTestHooks.Bind(env, fs);
    Lip.Cli.Internal.CliFileSystem.Bind(env, fs);
    await Config.Open(new HostServices(env), Root)
        .SetAsync(Scope.Workspace, ConfigStore.RestartKey, ConfigStore.RestartOnFailure, TestContext.Current.CancellationToken);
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

    tui.Press(ConsoleKey.UpArrow, 2);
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
    tui.Press(ConsoleKey.UpArrow, 2);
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
    Assert.Equal("", await tui.Config.GetAsync(Scope.User, ConfigStore.GithubProxyKey, TestContext.Current.CancellationToken));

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
    TestEnvironment env = new();
    SdkTestHooks.Bind(env, fs);
    Lip.Cli.Internal.CliFileSystem.Bind(env, fs);
    await Config.Open(new HostServices(env), Root)
        .SetAsync(Scope.User, ConfigStore.GithubProxyKey, proxy, TestContext.Current.CancellationToken);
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
    Assert.Null(await tui.Config.GetAsync(Scope.User, ConfigStore.GithubProxyKey, TestContext.Current.CancellationToken));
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
    Assert.Null(await tui.Config.GetAsync(Scope.User, ConfigStore.GithubProxyKey, TestContext.Current.CancellationToken));

    // ↑ from the first answer goes round to the last one, "later".
    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitFor(WorkspaceText.GithubLaterDetail);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone(WorkspaceText.GithubTitle);
    await Ticks(tui);

    Assert.DoesNotContain(WorkspaceText.GithubTitle, tui.Screen);
    Assert.Null(await tui.Config.GetAsync(Scope.User, ConfigStore.GithubProxyKey, TestContext.Current.CancellationToken));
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

    Assert.Null(await tui.Config.GetAsync(Scope.User, ConfigStore.GithubProxyKey, TestContext.Current.CancellationToken));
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
    Assert.Equal("", await tui.Config.GetAsync(Scope.User, ConfigStore.GithubProxyKey, TestContext.Current.CancellationToken));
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
    Assert.Null(await tui.Config.GetAsync(Scope.User, ConfigStore.GithubProxyKey, TestContext.Current.CancellationToken));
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

  #region Importing a modpack

  private static readonly string Downloads =
      OperatingSystem.IsWindows() ? @"C:\downloads" : "/downloads";
  private static readonly string PackZip = Path.Join(Downloads, "pack.zip");
  private static readonly string NewServer = Server("new");

  /// The folder that the folder browser of an import starts at: the one above the workspace.
  private static readonly string AboveRoot = Path.GetDirectoryName(Root)!;

  /// The Workspace page, whose clients install the modpack at PackZip as lip does.
  private static TuiHarness StartImport(
      out Modpacks modpacks, Language language = Language.En, int width = 120, int height = 36) {
    MockFileSystem fs = Files();
    Modpacks packs = new(fs, PackZip);
    modpacks = packs;
    return TuiHarness.Start(new TuiHarnessOptions {
      Language = language,
      Width = width,
      Height = height,
      FileSystem = fs,
      Pages = Pages(),
      CreateClient = packs.Client,
    });
  }

  /// From the list, Import modpack…, which is right above it, then the modpack.
  private static async Task ChooseModpack(TuiHarness tui) {
    await tui.WaitFor("● " + Root);
    tui.Press(ConsoleKey.UpArrow);
    await tui.WaitFor(WorkspacesText.ImportModpackDetail);
    tui.Snapshot("workspace-import-row");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {WorkspacesText.ImportTitle} ─");
    await Modpacks.TypeInBar(tui, Root, PackZip);
    await tui.WaitFor($"─ {WorkspacesText.ImportFolderTitle} ─");
  }

  [Theory]
  [InlineData(Language.En)]
  [InlineData(Language.ZhHans)]
  [InlineData(Language.ZhHant)]
  public async Task ImportModpack_AddsANewFolder_AndInstallsTheModpackInIt_AsLipInstallFile(
      Language language) {
    using TuiHarness tui = StartImport(out Modpacks modpacks, language);

    await ChooseModpack(tui);
    await tui.WaitUntilGone(PathPickerText.Reading);
    tui.Snapshot("workspace-import-folder");
    // A folder that does not exist yet: lip creates it.
    await Modpacks.TypeInBar(tui, AboveRoot, NewServer);

    // The plan of lip install <FILE>, run in the new workspace, which is added and selected.
    await tui.WaitFor($"[ {CommonText.Apply} ]");
    tui.Snapshot("workspace-import-plan");
    Assert.Contains(WorkspacesText.ImportOperation("pack.zip"), tui.Screen);
    Assert.Contains(GameSetup.EulaDryRunMessage, tui.Screen);
    Assert.True(tui.Fs.Directory.Exists(NewServer));
    Assert.Equal([Root, NewServer], tui.Workspaces.Read());
    Assert.Equal(NewServer, await tui.Invoke(() => tui.Context.Workspace));
    tui.Press(ConsoleKey.Enter);

    // The license, then the result.
    await tui.WaitFor($"[ {CommonText.Accept} ]");
    Assert.Contains(GameSetup.EulaUrl, tui.Screen);
    tui.Snapshot("workspace-import-eula");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor("✓ " + CommonText.Done);
    tui.Snapshot("workspace-import-done");
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone("✓ " + CommonText.Done);

    // Only the modpack chosen was asked for, and only in the new workspace.
    lock (modpacks.Opened) {
      Assert.NotEmpty(modpacks.Opened);
      Assert.All(modpacks.Opened, opened => Assert.Equal($"{NewServer}: {PackZip}", opened));
    }

    Assert.Contains(Modpacks.Pack, modpacks.State(NewServer));
    Assert.Contains(Modpacks.Game, modpacks.State(NewServer));
    Assert.False(tui.Fs.File.Exists(Path.Join(Root, ".lip", "state.json")));
    await tui.WaitFor("● " + NewServer);
  }

  [Fact]
  public async Task ImportModpack_RefusesAFolderThatIsNotEmpty_AndAddsNothing() {
    using TuiHarness tui = StartImport(out Modpacks modpacks);
    await ChooseModpack(tui);

    // Alpha has a workspace already.
    await ChooseFolder(tui, AboveRoot, Alpha);

    await tui.WaitFor($"{WorkspacesText.FolderNotEmpty}: {Alpha}");
    tui.Snapshot("workspace-import-not-empty");
    Assert.Equal([Root], tui.Workspaces.Read());
    Assert.Equal(Root, await tui.Invoke(() => tui.Context.Workspace));
    Assert.Empty(modpacks.Opened);

    // The browser is back, at that folder.
    tui.Press(ConsoleKey.Enter);
    await tui.WaitUntilGone($"{WorkspacesText.FolderNotEmpty}: {Alpha}");
    await tui.WaitFor($"{PathPickerText.Folder}  {Alpha}");
    Assert.Contains($"─ {WorkspacesText.ImportFolderTitle} ─", tui.Screen);

    // Esc goes back to the modpack, in its folder; the folder of the modpack is refused at
    // once.
    tui.Press(ConsoleKey.Escape);
    await tui.WaitFor($"─ {WorkspacesText.ImportTitle} ─");
    await tui.WaitFor($"{PathPickerText.Folder}  {Downloads}");
    await tui.WaitUntilGone(PathPickerText.Reading);
    await tui.WaitFor("pack.zip");
    tui.Press(ConsoleKey.DownArrow);
    tui.Press(ConsoleKey.Enter);
    await tui.WaitFor($"─ {WorkspacesText.ImportFolderTitle} ─");
    await ChooseFolder(tui, AboveRoot, Downloads);
    await tui.WaitFor(WorkspacesText.FolderNotEmpty);
    Assert.Equal([Root], tui.Workspaces.Read());
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ImportModpack_NotApplied_KeepsTheNewWorkspace(bool fails) {
    using TuiHarness tui = StartImport(out Modpacks modpacks);
    modpacks.DownloadFails = fails;
    await ChooseModpack(tui);
    await Modpacks.TypeInBar(tui, AboveRoot, NewServer);
    if (fails) {
      // The host cannot install the game: the install fails before it changes a package.
      await tui.WaitFor($"[ {CommonText.Apply} ]");
      tui.Press(ConsoleKey.Enter);
      await tui.WaitFor($"[ {CommonText.Accept} ]");
      tui.Press(ConsoleKey.Enter);
      await tui.WaitFor(CommonText.Failed);
      tui.Snapshot("workspace-import-failed");
      tui.Press(ConsoleKey.Enter);
    } else {
      // Cancel the plan.
      await tui.WaitFor($"[ {CommonText.Apply} ]");
      tui.Press(ConsoleKey.RightArrow);
      tui.Press(ConsoleKey.Enter);
    }

    await tui.WaitFor(WorkspacesText.ImportNotApplied);
    Assert.Equal([Root, NewServer], tui.Workspaces.Read());
    Assert.Equal(NewServer, await tui.Invoke(() => tui.Context.Workspace));
    Assert.True(tui.Fs.Directory.Exists(NewServer));
    Assert.False(tui.Fs.File.Exists(Path.Join(NewServer, ".lip", "state.json")));
  }

  [Fact]
  public async Task ImportModpack_IsNotOfferedByTheWorkspacePicker() {
    using TuiHarness tui = StartImport(out _);
    await tui.OpenWorkspaces();

    Assert.Contains(WorkspacesText.AddFolder, tui.Screen);
    Assert.DoesNotContain(WorkspacesText.ImportModpack, tui.Screen);
  }

  #endregion
}

/// A modpack in a ZIP file of the file system of a test, and clients that carry out lip install
/// as lip does, over that file system: the builds list of the server names the game of the
/// modpack, and the archive of that game is downloaded unless the test makes it fail.
internal sealed class Modpacks {
  public const string Pack = "example.com/pack";
  public const string Game = "1.21.50";

  public Modpacks(MockFileSystem fs, string zip) {
    Fs = fs;
    fs.AddFile(zip, new MockFileData(ZipOf(new() {
      ["lip.toml"] = $$"""
          format = 4
          id = "{{Pack}}"
          version = "1.0.0"

          [[variants.""]]
          side = "server"
          platform = "win-x64"
          deps = { "@modpack" = "*", "{{VirtualGame.LegacyId}}" = "{{Game}}" }
          """,
    })));
  }

  public MockFileSystem Fs { get; }

  /// Whether the archive of the game cannot be downloaded, which fails the install.
  public bool DownloadFails { get; set; }

  /// What the clients opened as a local archive, as "workspace: path". Lock it to read it.
  public List<string> Opened { get; } = [];

  /// A client of the workspace, which the interface makes.
  public LipWorkspace Client(IUserInteraction interaction, Func<Stream> hookOutput, string workspace) {
    Mock<Lip.Sdk.Infrastructure.IFileDownloader> downloader = new();
    downloader
        .Setup(d => d.DownloadFile(
            It.IsAny<Flurl.Url>(), It.IsAny<System.IO.Abstractions.IFileInfo>(),
            It.IsAny<Action<Flurl.Url>?>()))
        .Returns<Flurl.Url, System.IO.Abstractions.IFileInfo, Action<Flurl.Url>?>(Download);
    CacheService cache = new(Fs, new Lip.Sdk.Infrastructure.SilentUserInteraction());
    ArchiveProvider archives = new(
        Mock.Of<Lip.Sdk.Git.IGitRemoteClient>(), cache, Fs, downloader.Object);
    return TuiHarness.CreateWorkspace(
        Fs,
        interaction,
        hookOutput,
        workspace,
        new Recording(archives, workspace, this),
        gameProvider: new FakeGameProvider(Fs) {
          InstallFailure = DownloadFails ? new HttpRequestException("404") : null,
        },
        transport: new FakeHttpHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) {
              Content = new StringContent(
                  $$"""{ "server/win-x64": ["{{Game}}.01"] }""", Encoding.UTF8, "application/json"),
            })));
  }

  /// In a path picker that shows the folder at shown: types a path in its bar, and presses
  /// Enter, which chooses a file, or a folder that does not exist.
  public static async Task TypeInBar(TuiHarness tui, string shown, string path) {
    await tui.WaitFor($"[ {CommonText.Cancel} ]");
    await tui.WaitUntilGone(PathPickerText.Reading);
    tui.Press(ConsoleKey.Tab, modifiers: ConsoleModifiers.Shift);
    await tui.WaitFor($"Enter {PathPickerText.HintGo.Text}");
    tui.Press(ConsoleKey.Backspace, shown.Length);
    tui.Type(path);
    tui.Press(ConsoleKey.Enter);
  }

  /// Downloads the archive of the game, or fails as the test asks.
  private Task Download(
      Flurl.Url url, System.IO.Abstractions.IFileInfo destination, Action<Flurl.Url>? validate) {
    if (DownloadFails) {
      throw new HttpRequestException($"404 {url}");
    }

    Fs.Directory.CreateDirectory(destination.DirectoryName!);
    Fs.File.WriteAllBytes(destination.FullName, ZipOf(new() {
      ["bedrock_server.exe"] = "server",
      ["server.properties"] = "server-name=Dedicated Server",
    }));
    validate?.Invoke(url);
    return Task.CompletedTask;
  }

  /// The state file of a workspace.
  public string State(string workspace) =>
      Fs.File.ReadAllText(Path.Join(workspace, ".lip", "state.json"));

  private static byte[] ZipOf(Dictionary<string, string> files) {
    using MemoryStream memory = new();
    using (System.IO.Compression.ZipArchive zip = new(
        memory, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true)) {
      foreach ((string path, string content) in files) {
        using StreamWriter entry = new(zip.CreateEntry(path).Open());
        entry.Write(content);
      }
    }

    return memory.ToArray();
  }

  /// The archives of a client, which records the local archives that it opens.
  private sealed class Recording(IArchiveProvider inner, string workspace, Modpacks modpacks)
      : IArchiveProvider {
    public Task<ArchiveHandle> Open(Ref target) {
      if (target.Kind == RefKind.File) {
        lock (modpacks.Opened) {
          modpacks.Opened.Add($"{workspace}: {target.LocalPath}");
        }
      }

      return inner.Open(target);
    }

    public Task<IReadOnlyList<SpecVersion>> ListVersions(string spec) => inner.ListVersions(spec);

    public Task<string?> VersionCommit(string spec, SpecVersion version) =>
        inner.VersionCommit(spec, version);

    public Task<ArchiveHandle> OpenVersion(string spec, SpecVersion version) =>
        inner.OpenVersion(spec, version);

    public Task<string> ResolveGitRef(string spec, GitRef gitRef) =>
        inner.ResolveGitRef(spec, gitRef);

    public Task<ArchiveHandle> OpenCommit(string spec, string commit) =>
        inner.OpenCommit(spec, commit);

    public Task<Lip.Sdk.Sources.ISource> OpenAsset(IReadOnlyList<string> urls) =>
        inner.OpenAsset(urls);

    public Task Forget(string url) => inner.Forget(url);
  }
}
