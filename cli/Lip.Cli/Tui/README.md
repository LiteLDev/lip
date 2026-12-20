# The interface of lip

This directory is the interactive interface that `lip` runs without arguments
(`protocol/lip-tui.1.scd`). This guide is for whoever writes a page.

```
Tui/
  Terminal.cs, Screen.cs      primitives: ITerminal, ScreenBuffer, Rect, Style, Theme, TextWidth
  App.cs, App.Operations.cs   the shell: event loop, drawing, sidebar, focus, dialogs, operations
  AppContext.cs               what a page may use of the shell (Context)
  Page.cs                     the base class of a page, and Hint
  Pages.cs                    PageId, PageRequest, PageRegistry: the only list of the pages
  Operation.cs                Operation, OperationRun, ProgressItem, DaemonState, ToastKind
  ServerSetup.cs              IServerSetup: game versions, loader versions, lip setup
  I18n/L.cs                   Language, L.T, Languages
  I18n/CommonText.cs          shared text: buttons, hints, common words
  Widgets/                    ListView, ButtonRow, Form, TextField, TextViewer, dialogs, Ui
  Pages/<Name>/<Name>Page.cs  one directory per page
  Pages/<Name>/<Name>Text.cs  the text of that page
  Pages/GameConfig/, Pages/ModConfig/
                              the two editors of the Config page (Pages/Config), which owns
                              their list of sections and forwards the keys to them
```

`Servers/` (managed servers, `AnsiLog`) and `Workspaces/` (`WorkspaceList`) are not part of the
interface: `lip run --managed` and the daemon use them too.

## The screen

```
 lip 1.2.3 · D:\servers\survival                         ● Running     top bar (shell)
┌────────────┐┌─ Mods ──────────────────────────────────────────────┐
│ Workspace  ││                                                     │
│ Server   ● ││   the page draws here: Draw(screen, area, focused)  │
│ Mods       ││                                                     │
│ …          ││                                                     │
└────────────┘└─────────────────────────────────────────────────────┘
 ↑↓ Move  Enter Actions  Space Check  Esc Back            Saved.       hints (shell) · toast
```

The shell draws the top bar, the sidebar, the box of the content area with the title of the
page, the bottom bar, and the dialogs. A page draws only inside `area`.

The top bar only shows the selected workspace; it never takes the focus. The Workspace page,
the first of the sidebar, selects, adds and removes workspaces, beside what is known of the one
that has the focus. Its list (`Pages/Workspaces/WorkspaceListView`) is also that of the
workspace picker (`Pages/Workspaces/WorkspacePicker`, a dialog), which a flow that needs
another workspace selected opens with `Context.ChooseWorkspace()`. Neither installs anything,
but for Import modpack… of the Workspace page (not offered by the picker), which adds an empty
folder and installs the modpack in it as `lip install <FILE>` does: the Server page sets a
workspace up (`Pages/Server/ServerWizard`, as `lip setup` does).

- The terminal is at least 60×16; below that the shell shows a message, no page is drawn, and
  the only key that works is Ctrl+C, which quits.
- On a terminal narrower than 80 columns the sidebar shows icons while the page has the focus,
  and names while the sidebar has it. So `area` is at least **51×12** while the page has the
  focus, and may be as narrow as about 36 columns while the sidebar has it. Lay out for the
  size you are given; never assume 120×36.
- Write with `screen.WriteFit(x, y, width, text, style)` whenever the text may be longer than
  its room, and measure with `TextWidth.Of`, never `string.Length`: CJK characters take two
  columns. What is cut shows an ellipsis: `TextWidth.Fit` at its end, `TextWidth.FitEnd` at its
  start (a path), `PackageCells.FitMiddle` in its middle (an identity). A mark that belongs to
  the row, such as `●` for unsaved changes, is never cut off: fit the text to the room that
  the mark leaves.
- Wrap text with `TextWidth.Wrap`, for a `string` or a `StyledLine`: it breaks at spaces and
  between Chinese characters, a word that is longer than a line after the marks between its
  parts (`/ \ . - _ # @`), and never inside a character.
- A button that does nothing now looks disabled also while it has the focus: muted, never as
  one that can be pressed. `ButtonRow` skips a disabled button and draws it muted; a page
  that draws its own button underlines the muted one that has the focus
  (`Theme.Muted with { Underline = true }`), as the Server page does. A `Menu` marks the
  disabled row that the highlight is on with a gray bar, and says why below the rows.
- A list keeps its order and its highlight when it is read again: order the rows by what
  they are (`InstalledPackage.Listed` orders packages by identity), and select the row that
  was highlighted again (`ListView.Select`).

## Interaction rules

These hold on every page. Tests enforce some of them; reviewers check the rest.

| Key | Does |
|---|---|
| ↑ ↓ | Move in a list or a menu |
| ← → | Sidebar ↔ content, between panes or buttons side by side, change the value of an option |
| Enter | Open or carry out the selected item; on a row of a list, open its action menu |
| Space | Check (multi-select), switch a toggle |
| Esc | Back one level: dialog → content → sidebar; in the sidebar, ask to quit |
| Tab / Shift+Tab | Next / previous focus area, round the sidebar and the areas of the page |
| PgUp PgDn Home End | Page through a list or a text |
| Characters | Only where a text field has the focus |

- **Nothing is reachable only by a letter key.** There are no letter shortcuts at all, not even
  as an extra. Every action is a visible row or button that the arrow keys reach. The one
  exception is Ctrl+C: on the Server page while the server runs it stops the server, and
  everywhere else it asks to quit (the shell does that when the page does not take the key).
- Esc goes back one level, never further. Inside a page that is from an inner area to the one
  it was entered from (the tree of a file → the files, the input line of the server → its
  output), and only from the outermost one to the sidebar.
- Tab goes round: sidebar → first area of the page → … → last area → sidebar; Shift+Tab the
  other way. So a page returns false for Tab at its last area and for Shift+Tab at its first,
  and overrides `OnTabIn` to take the focus at its first or last area when Tab comes from the
  sidebar. Enter and → in the sidebar give the page the focus where it was.
- The bottom bar lists exactly the keys that work now. A page returns them from `Hints`; a
  dialog from its own `Hints`. Take them from `CommonText.Hint…` where one fits.
  - Every key that does something of its own is listed, and no key that does nothing now:
    `↑↓ Scroll` only while the text scrolls, `Tab Next` only while the page has more than one
    area that takes the focus.
  - Two keys that do the same are one hint: `Enter/Space Toggle`, `↑↓/Tab Move`,
    `←→/Tab Switch`. Not listed apart: Space where it presses what Enter presses (a button, a
    row of a menu), and ← or Tab where they leave the page as `Esc Back` does.
  - Order them by how much they matter. The bar shows a hint whole or not at all, in your
    order; where they do not all fit, it keeps the last one, Esc, then the keys that act
    (`Enter`, `Space`, `Ctrl+C`), and leaves the others out from the end. So the keys that page
    (`ListView.PageHints`, `PgUp/PgDn Page`, `Home/End Ends`) go last. A toast has at most
    half of the bar, and is cut further, to as little as ten columns, before Esc or a key
    that acts is left out.
- Every workspace operation goes through `Context.PlanAndRun`: preview (dry run) →
  `[Apply] [Cancel]` → the license when needed → progress → result. Cancel is "preview only".
  A plan that would change nothing has only `[Close]`. An operation that the user cancels
  ends in a dialog titled `… · Cancelled`, in the colors of a message, not of a failure.
- While the server of the selected workspace runs, nothing changes the workspace: no setup,
  install, uninstall or update, and no saving of `server.properties`, `allowlist.json` or
  `permissions.json` (`protocol/lip-tui.1.scd`, "Commands", "Configuration"). See "While the
  server runs" below.

### Copy rules

- Titles are at most three words.
- A label carries no explanation.
- An explanation is one sentence, shown only in a details area for the selected item (for
  example `ChoiceItem.Detail`).
- A placeholder gives one example (`my-server`).
- Only the text of the interface is translated. What a command says — the messages of
  `Lip.Sdk`, the lines of a dry run, errors — is shown as it is, in English.

## Writing a page

A page is a class in `Pages/<Name>/` in the namespace `Lip.Cli.Tui.Pages.<Name>`, derived from
`Page`. The registry in `Pages.cs` already lists all seven; do not edit it.

```csharp
namespace Lip.Cli.Tui.Pages.Mods;

public sealed class ModsPage(AppContext context) : Page(context) {
  private readonly ListView<InstalledPackage> _list = new(Row) {
    MultiSelect = true,
    Empty = () => ModsText.Empty,
  };
  private bool _loaded;

  public override string Title => ModsText.Title;

  public override IReadOnlyList<Hint> Hints =>
      [.. _list.Hints, CommonText.HintActions, .. _list.PageHints];

  public override void OnShown() => Load();

  public override void OnWorkspaceChanged() {
    _loaded = false;
    if (Context.CurrentPage == PageId.Mods) {
      Load();
    }
  }

  public override void Draw(ScreenBuffer screen, Rect area, bool focused) =>
      _list.Draw(screen, area, focused);

  public override bool OnKey(ConsoleKeyInfo key) {
    if (key.Key == ConsoleKey.Enter && _list.HasCurrent) {
      Context.ShowMenu(
          _list.Current.Identity,
          new MenuItem(ModsText.Update, Update),
          new MenuItem(ModsText.Uninstall, Uninstall, Enabled: _list.Current.Explicit));
      return true;
    }

    return _list.OnKey(key);
  }

  private void Load() =>
      Context.Background(() => Context.Client.ListPackages(), packages => {
        _list.Items = packages;
        _loaded = true;
      });
}
```

What `Page` gives you (all called on the thread of the interface):

| Member | When / what |
|---|---|
| `Title` | The entry of the sidebar and the title of the content box. From `XxxText`. |
| `Badge` | A short mark after the sidebar entry (`●` while the server runs). |
| `Hints` | The keys that work now, the most important first. Leave out Esc when Esc just goes back: the shell adds `Esc Back`. |
| `Draw(screen, area, focused)` | Draw inside `area`. `focused` is false while the sidebar or a dialog takes the keys: draw selections with `focused` so that they look inactive then. |
| `OnKey(key)` | Return true when the page took the key. What it does not take, the shell handles: Esc, ← and Tab go back to the sidebar; Ctrl+C asks to quit. So return false for ← at your leftmost pane, and for Tab at your last focus area. |
| `OnTabIn(backward)` | Tab (or Shift+Tab, `backward`) brought the focus from the sidebar: give it to your first (or last) focus area. A page with one area needs nothing. |
| `OnStart()` | Once, when the interface starts, for every page, before anything is drawn. The Workspace page starts the GitHub check here. |
| `OnShown()` / `OnHidden()` | The page becomes / stops being the one shown. Moving through the sidebar shows each page it passes, so `OnShown` must be cheap: start loading in the background. |
| `OnTick()` | Four times a second, for every page, shown or not. The screen is drawn again after each tick. |
| `OnWorkspaceChanged()` | Another workspace was selected, or an operation changed the selected one (`PlanAndRun` succeeded, or a page called `NotifyWorkspaceChanged`). For every page. Drop what you read. |
| `OnRequest(request)` | Another page navigated here with a `PageRequest`. |
| `CanLeave` / `ConfirmLeave(leave)` | Return false from `CanLeave` while there are unsaved changes. The shell then calls `ConfirmLeave` instead of leaving (for another page, another workspace, or quitting): show a dialog, and call `leave()` once the changes are saved or discarded. |

Rules that keep the pages working together:

- Touch only your own `Pages/<Name>/` directory and `cli/tests/Lip.Cli.Tests/Tui/<Name>PageTests.cs`.
  Put helper types in your page's namespace. When the shell lacks something, say so in the PR
  instead of changing shared files.
- **Never block the thread of the interface.** No `.Result`, no `.Wait()`, no file or network
  access in `Draw`, `OnKey` or `OnTick`. Use `Context.Background` (no dialog) or
  `Context.RunOperation` (progress dialog); both call you back on the thread of the interface.
  Do not write `Task.Run` + `Post` yourself: work that is of no workspace is
  `Context.Background(…, anyWorkspace: true)`.
- **`Context` is for the thread of the interface.** The work that `Background` and
  `RunOperation` run is not on it: read `Context.Client`, `Context.Workspace` and whatever
  else the work needs into locals first, and use only those in the work. `Post`,
  `SelfUpdate` and `DaemonStatus` are the members that any thread may call.
- A page lives as long as the interface, and the language may change while it runs: never
  store the result of `L.T` (or of an `XxxText` member) in a field. Persistent widgets take
  `Func<string>` for that reason.
- Business logic lives in `Lip.Sdk`. Call `Context.Client` (`LipClient`) and the other
  services; do not reimplement.
- An exception that escapes `OnKey`, a callback or `Draw` does not end the interface: the shell
  shows it as a failure (a page whose `OnTick` throws gets no more ticks, and a dialog whose
  `Draw` throws is closed). Do not rely on that; catch what you expect.
- Change the user configuration through `Context.Client.ConfigSet` / `ConfigDelete`; they are
  serialized within the process, so the keys do not overwrite each other.
- No reflection: lip is published trimmed, and a trim warning fails the publish.
- Within `Lip.Cli.Tui.Pages` (the Config page and its editors), `ModConfig` is the namespace
  `Lip.Cli.Tui.Pages.ModConfig`, not the type of `Lip.Sdk.Config`: write
  `Lip.Sdk.Config.ModConfig`. In tests, `AppContext` is ambiguous
  with `System.AppContext`: write `System.AppContext.BaseDirectory`, or alias
  `using TuiContext = Lip.Cli.Tui.AppContext;`.

### Requests between pages

`Context.Navigate(PageId.X, PageRequest.Y)` shows page X with the focus and then calls its
`OnRequest`. The requests are fixed, so that pages written at the same time agree:

| Request | To | The page then |
|---|---|---|
| `PageRequest.SetUpServer` | Server | sets up the selected workspace: game version, build, loader |
| `PageRequest.StartServer` | Server | starts the server of the selected workspace |
| `PageRequest.InstallFromSource` | Mods | asks for a package to install from a source |
| `PageRequest.GithubProxy` | Settings | asks for the GitHub proxy, tests it and saves it |

The Workspace page offers "a proxy" of its GitHub question by navigating to Settings with
`PageRequest.GithubProxy`; "direct" and "later" it handles itself.

## AppContext

`Context` in a page or a dialog. Everything is for the thread of the interface, but `Post`,
`SelfUpdate` and `DaemonStatus`, which any thread may call.

**Workspace**

| Member | |
|---|---|
| `Client` | The `LipClient` of the selected workspace. A new object after a switch: capture it in a local before a background task. |
| `Workspace` | The selected workspace, an absolute path. |
| `Workspaces` | The `WorkspaceList` (`Read`, `Add`, `Remove`, `Same`, `Normalize`). |
| `FileSystem` | The `IFileSystem` of the workspaces. Use it, not `System.IO.File`: tests run on a `MockFileSystem`. |
| `FullPath(path)` | A path, absolute or relative to the selected workspace, in canonical form. |
| `SwitchWorkspace(path, switched?)` | Selects a workspace of the list (after `ConfirmLeave` when needed). |
| `AddWorkspace(path, out error, switched?)` | Adds an existing directory to the list and selects it; false with a localized `error` otherwise. |
| `NotifyWorkspaceChanged()` | Tells every page that the workspace changed, after you changed it by other means than `PlanAndRun`. |
| `ClientFor(directory)` | A client for another directory. |
| `ChooseWorkspace()` | Opens the workspace picker: the workspace list of the Workspace page, in a dialog. |

**Parts of lip** (each is a seam that tests replace)

| Member | |
|---|---|
| `Version` | The version of lip. |
| `Catalog` | `ModCatalogClient` for levimc.org. It keeps what it read in memory, for every page: `GetIndex()` gives the same `CatalogIndex` for ten minutes, `GetDetail(id)` the file of a mod as long. So ask it each time you need the catalogue, and keep no copy with a staleness rule of your own. Pass a `CancellationToken` where the user can stop waiting: the request is abandoned once nothing waits for it. |
| `CurseForge` | `CurseForgeCatalogClient` for the projects of CurseForge, which Resources lists apart from the catalogue when CurseForge is the chosen source, never mixed with it. `Feed(search, sort)` gives the same `CurseForgeFeed` for ten minutes; `ReadNext()` reads one more page of 50, and `Listing` is what was read. `GetDetail(id)` gives the files of a project as versions. `Available` is false for a build without an API key: show the catalogue alone then. |
| `GithubProbe` | The reachability check, or null when the interface makes none. |
| `ServerSetup` | `IServerSetup`: `GameVersions(client, session?)`, `LoaderVersions(client, game, token, session?)`, `Setup(client, request, run)`. Use it instead of `LipClient.Setup` so that tests can fake it. |
| `SelfUpdate(client, checkOnly)` | `lip self-update [--check]` with a client that you read from `Client` before the operation started. For any thread. |
| `DaemonStatus()` | `lip daemon status`: a `DaemonState`, or null when no daemon listens. For any thread. |
| `OpenUrl(url)` | Opens an `http`/`https` URL in the browser; anything else is refused with a toast. |
| `Now` | The time now: count dates such as "3 days ago" (`Cells.Ago`) from it, never from the clock of the system, so that tests can fix it. |

**Server**

| Member | |
|---|---|
| `Servers` | The `ServerSessions` of the process: the servers that this process runs. |
| `Server` | The `WorkspaceServer` of the selected workspace that this process runs (null when none ever ran): `Running`, `Starting` (lip run has not started the program of the server yet: say "Starting", not "Running"), `Restarting`, `Stopping`, `ExitCode`, `StartedAt`, `LastLines(n)`, `Send(line)`, `Stop()`. |
| `ServerRunning` | Whether the server of the selected workspace runs: `Server` runs, **or another lip runs it** (a plain `lip run`, another daemon), which holds `.lip/server.lock`. |
| `ServerRunsElsewhere` | Whether another lip runs the server of the selected workspace: `ServerRunning` without a `Server` that runs. The Server page then says so, and offers neither to start it nor its output. |
| `IsServerRunning(workspace)` | The same as `ServerRunning` for any workspace of the workspace list. |
| `RefuseWhileServerRuns(title)` | When the server of the selected workspace runs: shows "Stop the server first." in a dialog with the title, and returns true. |
| `ServerRunsNow(workspace)` | As `IsServerRunning`, but it looks at the lock itself. **Not for the thread of the interface**: for the work of `Background` or `RunOperation`, right before it writes. |
| `StartServer(title)` | Starts it as the protocol defines; a failure before it starts is shown in a dialog titled `title`. A question that `lip run` asks before the server starts, such as whether to install Rosetta 2, opens a prompt. |
| `ManagedServers` | Whether servers keep running when the interface quits. |

The shell draws the screen again whenever a server changes or writes; a page just reads the
server in `Draw`.

### While the server runs

`ServerRunning` and `IsServerRunning` are cheap: the shell looks at the server locks of the
selected workspace and of the workspaces of the list about once a second, in the background,
and they answer from what it saw, so a server that another lip started may be up to a second
unseen. Read them in `Draw` and `OnKey` freely; where that second matters, call
`Context.ServerRunsNow(workspace)` in the background work itself. A server that
another lip runs is known to run and no more: `Server` is null or stopped for it, so use
`Server?.Running` where you need the server itself (its output, its input, stopping it).

`PlanAndRun` refuses by itself: it shows the message and carries nothing out, and it looks at
the lock again, off the thread of the interface, before the dry run and before the operation.
For anything else that must not happen meanwhile, such as saving a file of the server:

```csharp
private void Save() {
  if (Context.RefuseWhileServerRuns(GameConfigText.SaveTitle)) {
    return;
  }
  …
}
```

Show what cannot be done now as disabled, with `CommonText.StopServerFirst` as the reason: a
`MenuItem` takes it (`Reason`), and a page shows it in its details area for a disabled row.

```csharp
bool running = Context.ServerRunning;
Context.ShowMenu(
    package.Identity,
    new MenuItem(ModsText.Details, Details),
    new MenuItem(
        ModsText.Uninstall, Uninstall, Enabled: !running,
        Reason: running ? CommonText.StopServerFirst : null));
```

**Navigation and dialogs**

| Member | |
|---|---|
| `Navigate(page, request?)` | Shows a page with the focus in its content area. |
| `CurrentPage`, `ContentFocused` | What is shown, and where the focus is. |
| `FocusContent()`, `FocusSidebar()` | Moves the focus. The interface starts with the focus in the sidebar; the Workspace page may call `FocusContent()` from `OnStart`. |
| `Show(dialog)` / `Close(dialog)` | Pushes / removes a dialog. A dialog closes itself with `Close()`. |
| `Confirm(title, question, confirm, confirmed, cancel?)` | A question with two buttons. |
| `Message(title, message, style?)` | A message with a Close button. |
| `ShowMenu(title, items…)` | The action menu of a row. |
| `Toast(text, kind?)` | A message at the right of the bottom bar for six seconds. |
| `Idle` | No dialog and no operation is open. Ask unprompted questions only when it is true. |
| `RequestQuit()` | Asks to quit, as Esc in the sidebar does. |

**Operations**

| Member | |
|---|---|
| `Post(action)` | Runs `action` on the thread of the interface. For any thread. |
| `Background(work, done, failed?, anyWorkspace?)` | Runs `work` off the thread without a dialog, then `done(result)` on it. Without `failed`, a failure is a toast. What the work read is taken to be of the selected workspace: `done` and `failed` are dropped when another workspace was selected meanwhile. |
| `Background(…, anyWorkspace: true)` | The same for work that is of no workspace (the workspace list, the catalogue, the user configuration, the daemon, the GitHub check): its callbacks are called whatever is selected by then. |
| `RunOperation(title, action, succeeded?, cancellable?)` | Runs a command with a progress dialog; then `succeeded(operation)`, or the failure dialog. Returns false when another operation runs. `operation.Log` holds what the command said. |
| `RunOperation<T>(title, action, succeeded, cancellable?)` | The same for a command with a result. |
| `PlanAndRun(title, run => …, done?, session?, notApplied?)` | The standard flow of a workspace operation. `run` is an `OperationRun`: `DryRun`, `AcceptEula`, `Token`, `Session`; return what the command returns, an `OperationResult`. Pass `run.Session` on, and `confirmed: true` where `LipClient` has it. `notApplied` is called when the operation is not carried out: the plan cancelled, the license declined, or the dry run or the operation failed or cancelled, once the user closed the dialog that says so. Say then what a flow did before the operation. |
| `ShowResult(title, operation, done?)` | The messages of a finished operation, ending with `✓ done`. |
| `ShowFailure(title, exception, cancelled?, log?)` | The failure dialog; the report goes to `.lip/logs` of the selected workspace. |

The messages of a command (`IUserInteraction`) go to the log of the operation that runs, or to
the toast when none runs; a question of a command (`Ask`) opens a prompt.

```csharp
// The workspace list is of no workspace: it is shown whichever one is selected by then.
WorkspaceList workspaces = Context.Workspaces;
Context.Background(
    () => Task.FromResult(workspaces.Read()), paths => _list.Items = paths,
    anyWorkspace: true);

// lip self-update: the client is read here, not in the operation.
LipClient client = Context.Client;
Context.RunOperation(
    SettingsText.CheckUpdates, _ => Context.SelfUpdate(client, checkOnly: true), Checked);
```

```csharp
// lip install, as every workspace operation goes.
LipClient client = Context.Client;
Context.PlanAndRun(
    ModsText.InstallTitle(package),
    run => client.Install(
        [package], run.DryRun, run.Token, run.AcceptEula, confirmed: true, run.Session));

// lip uninstall, which is never a setup.
Context.PlanAndRun(
    title, run => client.Uninstall(identities, run.DryRun, run.Token, run.Session, confirmed: true));
```

### Sessions

`PlanAndRun` calls the operation twice: for the dry run, and, once the user applied the plan,
for real. Both get the same `OperationSession` (`Lip.Sdk.PublicApi`) in `run.Session`. A
command that is given a session reads of the network only what no command of the session
read before it: the operation does not list the tags, resolve the refs, fetch the package
files or download the archives that its dry run already did. It still takes the workspace
lock, reads the state file and solves again, so what it does is right for the workspace as it
is then. **Always pass `run.Session` on**; without it the operation repeats the whole dry run.

The command returns an `OperationResult` (`Lip.Sdk.Mcmod`): `Changes` (whether anything
changes, or would), `OnlyStateFile` (nothing but what lip records of the packages) and
`OnlySources` (of that, nothing but the sources recorded for packages that stay as they are).
Return it from the operation: when the dry run says that nothing would change, the plan has
only `[Close]`. Do not look at the lines of the log for that. Where a page asks for an
operation that the user did not word, it decides what counts as a change: Update on the Mods
page means the newest version that fits, so a result that is `OnlySources` is nothing to
carry out there (`ModsPage.Newest`).
The result of the operation does not show again the lines that its plan showed, such as what
was resolved.

A flow that reads something before its operation holds one session from its first read to
the end, so that the operation reads nothing twice. The setup of the Server page does:

```csharp
private OperationSession _session = new();          // a new one each time the wizard starts

// The versions, read in the session.
LipClient client = Context.ClientFor(directory);
IServerSetup setup = Context.ServerSetup;
OperationSession session = _session;
Context.Background(() => setup.GameVersions(client, session), versions => …);
Context.RunOperation(title, token => setup.LoaderVersions(client, game, token, session), …);

// The setup, in the same session: it reads the builds list and LeviLamina no more.
Context.PlanAndRun(
    SetupText.SetUpTitle, run => setup.Setup(client, request, run), done, session);
```

`LipClient.GameVersions(session)`, `LoaderVersions(game, token, session)`, `Install`,
`Update`, `Uninstall` and `Setup` take the session as their last argument. A session works
with any client, of any workspace. It keeps what a dry run downloaded in memory until the
operation stores it in the cache: make a new one for each flow, and let go of it with the
flow.

**Language**

| Member | |
|---|---|
| `Language` | The interface language now. |
| `LanguageSetting` | The value of the configuration key `language`, null for "follow the system". |
| `ClientLanguage` | The language of the client's locale, or null. |
| `SetLanguage(setting)` | Sets or (null) removes the key; the screen changes at once. |

## Widgets

All in `Lip.Cli.Tui.Widgets`. A widget is a plain object that a page owns: call its `Draw`
from your `Draw`, pass it keys from your `OnKey` (it returns whether it took the key), and
include its `Hints` in yours.

| Widget | For | Keys it takes |
|---|---|---|
| `ListView<T>(render)` | A scrolling list. `Items`, `Selected`, `Current`/`HasCurrent`, `Select(match)`. `MultiSelect` + `Checked` + `CanCheck` + `Targets` (the checked rows, or the selected one). `Wrap`. `Empty`. `Hints` (↑↓, Space) and `PageHints` (PgUp/PgDn, Home/End, while it has more rows than it shows: put them last). | ↑ ↓ PgUp PgDn Home End, Space with `MultiSelect`. Without `Wrap`, ↑ on the first row and ↓ on the last return false, so that you can move the focus to what is above or below. Enter is yours. |
| `ButtonRow(buttons…)` | Buttons side by side: `new Button(() => Text.Start, Start) { Enabled = () => … }`. `Draw(screen, x, y, focused)`. | ← → (false at the ends), Enter, Space |
| `Form(fields…)` | Rows of `TextRow`, `ChoiceRow`, `ToggleRow`; `Stacked` puts labels above values, and wraps a label that is longer than the form is wide (`HeightFor(width)`). | ↑ ↓ Tab Shift+Tab between fields (false at the ends); the rest goes to the field. Enter is yours. Its `Hints` name ↑↓; name Tab yourself. |
| `TextRow` | A text with a placeholder. `Value` is trimmed. | characters, ← → Home End Backspace Delete |
| `ChoiceRow` | One of several options, drawn `‹ value ›`. `Selected`. | ← → and Space |
| `ToggleRow` | On or off, drawn `[x]`. `On`. | Space |
| `TextField` | The bare text field, for a search box or an input line. | as `TextRow` |
| `TextViewer` | Scrolling text: `SetText(string)` or `Lines` (styled). Wraps as `TextWidth.Wrap` does, keeps indentation. `ScrollToEnd()`. `Hints` are empty unless it scrolls. | ↑ ↓ PgUp PgDn Home End while `Scrollable` |
| `FocusRing(count)` | Which area of the page has the focus. | Tab / Shift+Tab (false at the ends) |
| `Panes.Columns(area, left)`, `Panes.Rows(area, top)` | Split an area in two. | — |
| `Ui.Panel(screen, rect, title, focused)` | A titled box inside the page; returns its inside. | — |

Dialogs (`Context.Show(new …)`); each takes every key until it closes:

| Dialog | For |
|---|---|
| `ConfirmDialog(title, lines, buttons, chosen?, border?, fromEnd?)` | Lines that scroll above buttons. Enter presses the chosen button; **Esc presses the last one**, so put the button that changes nothing last. |
| `PromptDialog(title, fields, submit, cancel?, validate?)` | One or more text fields. A long label, such as a question of a command, is wrapped. `validate` returns a localized error to keep the dialog open. |
| `ChoiceDialog(title, items, chosen, cancel?, selected?, note?)` | Choose one of a list; `ChoiceItem.Detail` is the one-sentence explanation in the details area. `note` is one sentence above the list that the user must know before they choose. |
| `Menu(title, items)` | The action menu of a row (`Context.ShowMenu`). An item with `Enabled: false` is shown muted and skipped; with a `Reason` too, ↑ and ↓ stop at it, the menu shows the reason below the actions, and Enter does nothing. |
| `ViewerDialog(title, text or lines)` | A large scrolling text, such as a README. |
| `PathPicker.Folder` / `.OpenFile` / `.SaveFile` | A path, from a small file browser: see "Asking for a path". **Never ask for a path with a `PromptDialog`.** |
| `ProgressDialog` | Shown by `RunOperation`; you do not create it. |

To write your own dialog, derive from `Dialog`: `Hints`, `Draw(screen)` (use
`Ui.DialogFrame`), `OnKey(key)`, `Close()`, and `Context`.

### The details of a mod

`ModDetails` shows a mod of the catalogue as the Resources page does: its description, then
Author, Source, Downloads, Popularity (the heat of `CatalogPopularity`), Resource ID, Latest,
Platform, Game, Tags, License, Depends, Updated. Use it
wherever a mod is shown, so that it reads the same everywhere.

- In a pane of a page: keep one `ModDetails`; in `Draw` call
  `Show(mod, detail, failed)` (the `CatalogDetail` once you read it, `failed` when it cannot
  be read, neither while it is on its way) and `Draw(screen, rect)`. While the pane has the
  focus pass it the keys (`OnKey` scrolls, and returns false when nothing scrolls) and list
  its `Hints` and, last, its `PageHints`. Give the pane the focus only while `Scrollable`.
- In a dialog: `Context.Show(new ModDetailsDialog(mod))` shows the same details above
  `[ README ] [ Open in browser ] [ Close ]`. It reads the file of the mod itself; pass the
  `CatalogDetail` as the second argument when you have it.
- For an installed package, find its mod with `CatalogIndex.Find(package.Identity)`; null
  means that the catalogue has no such mod.

```csharp
ModCatalogClient catalog = Context.Catalog;
string identity = _list.Current.Identity;
Context.Background(
    () => catalog.GetIndex(),
    index => {
      if (index.Find(identity) is { } mod) {
        Context.Show(new ModDetailsDialog(mod));
      } else {
        Context.Toast(ModsText.NotInCatalogue);   // a text of your page
      }
    },
    anyWorkspace: true);
```

`Cells` has what such rows are written with: `Pad`, `PadLeft`, `Date`, `BareName`, and
`Compact` (55.9k) and `Count` (55,912) for numbers.

A page with two areas:

```csharp
private readonly FocusRing _focus = new(2);   // 0: the actions, 1: the list

public override bool OnKey(ConsoleKeyInfo key) {
  if (_focus.OnKey(key)) {
    return true;                              // Tab moved between the areas
  }

  if (_focus.Index == 0) {
    if (_actions.OnKey(key)) {
      return true;
    }

    return key.Key == ConsoleKey.DownArrow && _focus.Next();
  }

  if (_list.OnKey(key)) {
    return true;
  }

  return key.Key == ConsoleKey.UpArrow && _focus.Previous();   // ↑ on the first row
}

// Tab from the sidebar starts at the actions, Shift+Tab at the list.
public override void OnTabIn(bool backward) => _focus.Index = backward ? 1 : 0;
```

### Asking for a path

Wherever the user gives a path, show a `PathPicker` (`Widgets/PathPicker.cs`, its text in
`PathPickerText.cs`): a path bar, the list of the folder shown, and buttons. Typing a path stays
possible, in the bar, but is never the only way.

| Factory | Chooses | Buttons |
|---|---|---|
| `PathPicker.Folder(title, start, chosen, cancel?, validate?)` | A folder that exists. | `[ Select this folder ] [ New folder… ] [ Cancel ]`; New folder… asks for a name, creates the folder and shows it. |
| `PathPicker.Folder(…, mayNotExist: true)` | A folder that exists, or one that lip creates later: nothing is created. | The same; New folder… chooses the folder of that name in the one shown, and a path typed in the bar that does not exist is chosen as it is, unless a name in it is none or a file is in its way. When `start` does not exist, the bar has the focus and holds it: reopen the picker with the folder that was chosen and it is not lost. |
| `PathPicker.OpenFile(title, start, extensions, chosen, cancel?, validate?)` | A file that exists and ends with one of `extensions` (`[".zip"]`, any case; `[]` for every file): Enter on it. | `[ Cancel ]` |
| `PathPicker.OpenFile(…, orFolder: true)` | Such a file, or the folder shown. | `[ Select this folder ] [ Cancel ]` |
| `PathPicker.SaveFile(title, start, fileName, extension, chosen, cancel?, validate?)` | The folder shown and the name typed in the field below the list, which starts with `fileName`; `extension` (`".zip"`, `""` for none) is added to a name without it. The file may exist: ask before you overwrite it. | `[ Save ] [ New folder… ] [ Cancel ]` |

- `start` is the folder shown first, usually `Context.Workspace`. When it does not exist, the
  nearest folder above it that does is shown, and the roots when there is none.
- `chosen(path)` gets a full path in canonical form (`WorkspaceList.Normalize`: no separator at
  its end unless it is a root), after the dialog has closed. `cancel()` is called when the user
  gives up (Esc in the list, the file name or the buttons, or `[ Cancel ]`).
- `validate(path)` returns one line, in the language of the interface, that says why the path
  cannot be taken, or null. The dialog shows it and stays open. It runs on the thread of the
  interface: decide from the path alone, and check the file system after `chosen`, in the
  background.
- The list has `..` first, then the folders (with a separator after the name), then the files.
  Entries whose name starts with a dot (`.lip`) and hidden or system ones are left out; a path
  to one can still be typed. At most `PathPicker.MaxEntries` folders and as many files of a
  folder are listed, and a line says so when there are more.
- Keys: ↑ ↓ PgUp PgDn Home End move; Enter or → opens a folder; Enter on `..` or ← goes up, from
  a root to the roots (the drives on Windows, `/` elsewhere), with the folder just left
  selected. Tab and Shift+Tab go round the bar, the list, the file name and the buttons, and
  so do ↑ and ↓ at the ends of the list. In the bar, Enter goes to the path typed (absolute, or
  relative to the folder shown; quotes around it are dropped) and Esc goes back to the list.
- The file system is read in the background through `Context.FileSystem`; while it is, a line
  says `Reading…` and the list takes no key. A folder that cannot be read says so in one line
  and is left with `..`.

```csharp
// A folder that the caller creates later: it may not exist yet.
Context.Show(PathPicker.Folder(title, Context.Workspace, folder => Use(folder), mayNotExist: true));

// Add a folder to the workspace list ([ New folder… ] creates one first).
Context.Show(PathPicker.Folder(WorkspacesText.AddFolder, Context.Workspace, folder => {
  if (!Context.AddWorkspace(folder, out string? error)) {
    Context.Message(WorkspacesText.AddFolder, error!, Theme.Bad);
  }
}));

// A file to write, in the workspace unless another folder is chosen.
Context.Show(PathPicker.SaveFile(
    title, Context.Workspace, "package.zip", ".zip", output => Write(output)));

// Mods, install from a source: a local .zip, a .toml package file, or the folder of a package.
Context.Show(PathPicker.OpenFile(
    ModsText.InstallLocal, Context.Workspace, [".zip", ".toml"], path => Install(path), orFolder: true));
```

In a test, wait for the folder before pressing keys: the list takes none while it is read.

```csharp
await tui.WaitFor($"[ {CommonText.Cancel} ]");        // the picker is drawn
await tui.WaitUntilGone(PathPickerText.Reading);      // and has read its first folder
tui.Press(ConsoleKey.DownArrow);
tui.Press(ConsoleKey.Enter);                          // into the first folder
await tui.WaitFor($"{PathPickerText.Folder}  {path}"); // the path bar; then its entries
```

## Text and languages

The interface has three languages: English, Simplified Chinese, Traditional Chinese
(`protocol/lip-tui.1.scd`, "Language"). There are no resource files; the compiler checks that
every text has all three:

```csharp
public static class ModsText {
  public static string Title => L.T("Mods", "模组", "模組");
  public static string Empty => L.T("No mods yet.", "还没有模组。", "還沒有模組。");
  public static string InstallTitle(string package) =>
      L.T($"Install {package}", $"安装 {package}", $"安裝 {package}");
}
```

- Every text that the interface itself shows goes through `L.T(en, zhHans, zhHant)`, in your
  `XxxText` class, as properties or methods (never fields).
- Reuse `CommonText` for buttons (`Ok`, `Cancel`, `Apply`, `Save`, `Discard`, …), hints and
  common words, so that they read the same everywhere. What two pages name is there too:
  `SetUpServer`, `GetMods`, `AutoRestart`, `ConnectDirectly`, `NoMods`, `Saved`,
  `ChangedOnDisk`, `Overwrite`, `DiscardTitle`, `DiscardQuestion`, `StopServerFirst` (why
  something is disabled while the server runs). When your page needs a text that
  another page has, move it to `CommonText` instead of writing it again.
- One word for one thing: a directory is a folder (文件夹, 資料夾), and a URL is 网址 (網址).
- Use the real Traditional Chinese terms (伺服器, 設定, 檔案, 模組, 工作區), not a character by
  character conversion of the Simplified text.
- `L.T` reads the language of the interface that the calling thread or task belongs to. That
  is set up for the thread of the interface and everything it starts. Several interfaces with
  different languages run in one daemon, so there is no process-wide language.
- Keep keys (`Enter`, `Esc`, `Space`, `Tab`) and names (`lip`, `LeviLamina`, `GitHub`,
  `server.properties`) untranslated.

## Tests

`cli/tests/Lip.Cli.Tests/Tui/TuiHarness.cs` runs the interface in the test process on a fake
terminal. Drive it only with the keys a user has; assert on the text of the screen.

```csharp
[Fact]
public async Task Uninstall_AsksForThePlan_ThenRemovesThePackage() {
  using TuiHarness tui = TuiHarness.Start(new TuiHarnessOptions { Language = Language.ZhHans });
  await tui.GoTo(PageId.Mods);                 // Esc, arrows and Enter, as a user would
  await tui.WaitFor("github.com/acme/Alpha");

  tui.Press(ConsoleKey.Enter);                 // the action menu
  await tui.WaitFor(tui.Text(() => ModsText.Uninstall));
  tui.Press(ConsoleKey.DownArrow);
  tui.Press(ConsoleKey.Enter);
  await tui.WaitFor($"[ {CommonText.Apply} ]");
  tui.Snapshot("mods-uninstall-plan");         // written only when LIP_TUI_DUMP is set
  …
}
```

| Member | |
|---|---|
| `TuiHarness.Start(options?)` | Starts the interface. Not async on purpose: afterwards `L.T` on the test's own flow is in the language of the interface, so `CommonText.Apply` and your `XxxText` members match the screen. |
| `Press(key, times?, modifiers?)`, `Type(text)`, `Interrupt()` | Keys. They return at once. |
| `WaitFor(text)`, `WaitUntilGone(text)`, `WaitFor(predicate)` | Wait for the screen (15 s). Use these for anything that runs in the background. |
| `Settle()` | Waits until every key pressed so far is handled and drawn. Use it before asserting that something did *not* happen, and before `Invoke` when keys are still on their way. |
| `Screen` | The screen as text, one row per line, without trailing spaces. |
| `StyleOf(text)` | The style of the first cell of the first place where the screen shows the text: to assert that something is drawn as disabled, as a failure, or as neither. |
| `GoTo(page)` | Goes to a page through the sidebar and waits until its content has the focus. |
| `Invoke(func)` | Runs code on the thread of the interface (to read page or context state). |
| `Text(() => XxxText.Y)` | A text in the language of the interface, wherever it is called. |
| `Quit()` | Ctrl+C, then Enter; returns the exit code. `Dispose` ends the interface too. |
| `Resize(w, h)` | Another terminal size. |
| `Dump(writer or path, name?)`, `Snapshot(name)` | Write the current frame as text for visual review. |
| `SetServerRunning(running, workspace?)` | Makes the server of a workspace (the selected one when not given) run as one that another lip runs, or stop, and waits until the interface has seen it: `Context.ServerRunning` is true from then on. No process is started. |
| `SetServerLockHeld(held, workspace)` | The same without waiting, for a server that starts between two looks of the interface. |
| `Fs`, `Root`, `Workspaces`, `Servers`, `Context`, `Config`, `OpenedUrls`, `ClientWorkspaces`, `InteractionOf(client)`, `WorkspaceOf(client)` | The fake world. |

What `TuiHarnessOptions` replaces:

| Option | Fakes |
|---|---|
| `Language`, `Width`, `Height` | The client language (null: none) and the terminal size. |
| `FileSystem` | The `MockFileSystem` of the workspaces and the configuration; fill it before `Start` (for example a `.lip/state.json`: `TuiHarness.StateWithGame`). |
| `CreateClient` | The `LipClient` of a workspace. Wrap `LipClient.Create(fs, interaction, hookOutput, workspace)` or build a client with mocked services to fake or record commands; `InteractionOf(client)` is how a fake command talks to the user. |
| `Catalog` | The JSON text of a catalogue URL (`ModCatalogClient.BaseUrl + "index.json"`, `ModCatalogClient.DetailUrl(id)`). The interface asks for each URL once: its catalogue client keeps what it read. |
| `CatalogRequest` | The same as a task, with the token that is cancelled when the request is abandoned. |
| `GithubProbe` | `new GithubProbe((url, token) => Task.FromResult(200))`. |
| `ServerSetup` | `harness => new FakeServerSetup(harness)`: two games, two loaders, a setup that records its calls (`Calls`) and their sessions (`Sessions`), asks for the license, and returns `Result` (`OperationResult.Changed` unless you set it). |
| `SelfUpdate`, `DaemonStatus` | `lip self-update` and `lip daemon status`. |
| `ManagedServers`, `Servers` | Whether servers outlive the interface, and the `ServerSessions`. |
| `Pages` | Other pages than those of lip (the shell tests use their own). |
| `DescribeFailure` | The failure report; by default nothing is written. |

`TestClients.CmdWorkspace()` and `TestClients.CmdClient(…)` give a workspace on the disk whose
server is `cmd.exe` (Windows only), for tests of the Server page. For a page that only needs
"the server runs", use `SetServerRunning` instead:

```csharp
await tui.SetServerRunning(true);
tui.Press(ConsoleKey.Enter);                     // the action menu of a row
await tui.WaitFor(tui.Text(() => ModsText.Uninstall));
tui.Press(ConsoleKey.DownArrow);                 // to the disabled action
await tui.WaitFor(CommonText.StopServerFirst);   // its reason
```

A fake operation returns its result itself: `OperationResult.Changed`,
`OperationResult.Unchanged`, or `new OperationResult(Changes: true, OnlyStateFile: true)`.

Each page has `cli/tests/Lip.Cli.Tests/Tui/<Name>PageTests.cs`; extend that file. What leads from
one page to another is tested with the pages of lip in `FlowTests.cs`. Run at least one flow
in `zh-Hans` and one in `zh-Hant`.

`Press` and `Type` return at once. Before asserting on the screen, wait for what the keys
lead to (`WaitFor` its text), or `Settle()` when nothing new is shown; a test that reads the
screen right after `GoTo` reads it before the page has loaded.

### Looking at the frames

```
set LIP_TUI_DUMP=%TEMP%\lip-frames
dotnet test cli/tests/Lip.Cli.Tests --filter "FullyQualifiedName~ModsPageTests"
```

Every `tui.Snapshot("name")` then writes `name-<language>-<W>x<H>.txt`. Take snapshots at
120×36 and 60×16 in all three languages and read each frame: nothing cut off or misaligned,
CJK columns aligned, the bottom bar listing exactly the keys that work, nothing reachable only
by a letter. Delete the directory afterwards; do not commit frames.

### Before you push

```
dotnet test cli/tests/Lip.Cli.Tests --filter "FullyQualifiedName~Tui|FullyQualifiedName~Daemon"
dotnet test
dotnet format --verify-no-changes
dotnet build -warnaserror -p:EnforceCodeStyleInBuild=true
dotnet publish cli/Lip.Cli -o <temp dir> -r win-x64 --self-contained -p:DebugType=embedded
```

The last one fails on a trim warning. For a manual run never touch the user's daemon: use a
Debug build with `LIP_DAEMON_ENDPOINT=<unique name>`, and `lip daemon stop` afterwards.
