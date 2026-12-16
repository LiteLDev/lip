using System.IO.Abstractions;
using Lip.Cli.Host;
using Lip.Cli.Servers;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.Server;
using Lip.Cli.Tui.Pages.Workspaces;
using Lip.Cli.Tui.Widgets;
using Lip.Cli.Workspaces;
using Lip.Sdk.Config;
using Lip.Sdk.Infrastructure;
using Lip.Sdk.Mcmod;
using Lip.Sdk.PublicApi;
using Lip.Sdk.Services;

namespace Lip.Cli.Tui.Pages.Workspace;

/// The Workspace page: the workspace list (prot/lip-tui.1.scd, "Workspaces"), from which the
/// user selects, adds or removes a workspace, beside what is known of the workspace that has the
/// focus: its game, loader, mods, server and the settings of its server. Where the page is
/// narrow, only the pane that has the focus is shown. It also makes the reachability check of
/// GitHub when the interface starts, and asks the user about it when it fails
/// (prot/lip-tui.1.scd, "GitHub reachability").
public sealed class WorkspacePage : Page {
  // The narrowest page that shows the list and the information side by side.
  private const int WideWidth = 72;

  // How many ticks pass between two readings of the workspace with the focus.
  private const int TicksPerRead = 8;

  // The keys of server.properties that the information shows.
  private const string LevelNameKey = "level-name";
  private const string GameModeKey = "gamemode";
  private const string PortKey = "server-port";

  /// The areas of the page that take the focus, in the order of Tab.
  private enum Area {
    List,
    Info,
  }

  /// What was read of a workspace: its packages, or why they were not read; whether its server
  /// is restarted, unknown when that was not read; its server.properties, when it has one that
  /// was read; whether it has a package file.
  private sealed record Info(
      IReadOnlyList<InstalledPackage>? Packages,
      string? Error,
      bool? AutoRestart,
      ServerProperties? Properties,
      bool Manifest);

  private readonly WorkspaceListView _list;
  private readonly TextViewer _info = new();
  private Area _focus;

  // What was read of each workspace, by path, and the workspaces being read.
  private readonly Dictionary<string, Info> _infos = new(WorkspaceList.PathComparer);
  private readonly HashSet<string> _reading = new(WorkspaceList.PathComparer);

  // Counts the times that what was read was forgotten: a reading that started before is not
  // taken.
  private int _generation;

  // The ticks while the page is shown.
  private int _ticks;

  // The workspace that was selected when the page last heard of it.
  private string? _selected;

  // The workspace that the information was last shown of: for another one, the information
  // scrolls back to its start.
  private string? _shownInfo;

  // Why GitHub was not reached, until the interface asks the user about it.
  private string? _githubFailure;

  // Why GitHub was not reached, while the Settings page is asked to take over the question and
  // is not shown yet: the page shown may have kept the user.
  private string? _githubHandover;

  public WorkspacePage(AppContext context) : base(context) {
    _list = new WorkspaceListView(() => Context);
  }

  public override string Title => WorkspaceText.Title;

  public override IReadOnlyList<Hint> Hints =>
      _focus == Area.Info ? [.. _info.Hints, CommonText.HintNext]
          : _list.OnActions ? [CommonText.HintMove, CommonText.HintSelect, CommonText.HintNext]
          : [
            CommonText.HintMove, CommonText.HintActions, CommonText.HintNext,
            .. _list.PageHints,
          ];

  /// Adds a workspace from a modpack that lip --open was given (prot/lip-uri.7.scd, "Opening a
  /// file"): the user chooses the folder only.
  public void OpenModpack(string modpack) => _list.OpenModpack(modpack);

  /// The interface starts on this page, with the list ready for Enter.
  public override void OnStart() {
    Context.FocusContent();
    _selected = Context.Workspace;
    _list.SelectCurrent();
    CheckGithub();
  }

  public override void OnShown() {
    Forget();
    _list.Load();
  }

  public override void OnWorkspaceChanged() {
    Forget();
    if (_selected is null || !WorkspaceList.PathComparer.Equals(_selected, Context.Workspace)) {
      // Another workspace was selected: the focus goes to it.
      _selected = Context.Workspace;
      _list.SelectCurrent();
    }
  }

  public override void OnTabIn(bool backward) => _focus = backward ? Area.Info : Area.List;

  public override void OnTick() {
    AskAboutGithubWhenIdle();
    if (Context.CurrentPage != PageId.Workspace) {
      return;
    }

    _list.OnTick();
    // What the workspace with the focus has is read again as often as the list: another
    // interface or a command may change it. What was read stays shown meanwhile.
    if (++_ticks % TicksPerRead == 0 && _list.Current is { } entry) {
      Read(entry, again: true);
    }
  }

  public override void Draw(ScreenBuffer screen, Rect area, bool focused) {
    _list.Start();
    WorkspaceEntry? entry = _list.Current;
    if (entry is not null) {
      Read(entry);
    }

    if (!WorkspaceList.PathComparer.Equals(entry?.Path ?? "", _shownInfo ?? "")) {
      _shownInfo = entry?.Path;
      _info.ScrollToStart();
    }

    _info.Lines = Lines(entry);
    bool onList = _focus == Area.List;
    if (area.Width >= WideWidth) {
      // The list is as wide as its widest row and the box around it, within bounds.
      (Rect left, Rect right) = Panes.Columns(
          area, Math.Clamp(_list.Widest + 4, 30, area.Width / 2));
      _list.Draw(
          screen, Ui.Panel(screen, left, WorkspaceText.List, focused && onList),
          focused && onList);
      _info.Draw(screen, Ui.Panel(screen, right, WorkspaceText.Details, focused && !onList));
    } else if (!onList) {
      _info.Draw(screen, area);
    } else if (area.Height > 6) {
      // There is no room for the information beside the list: below it, two lines about the
      // row that has the focus, and Tab shows the rest.
      _list.Draw(screen, area.Shrink(bottom: 3), focused);
      int y = area.Bottom - 3;
      screen.Write(area.X, y, new string('─', area.Width), Theme.Border);
      List<string> details = _list.Details(area.Width);
      for (int i = 0; i < details.Count && i < 2; i++) {
        screen.Write(area.X, y + 1 + i, details[i], Theme.Muted, area.Right);
      }
    } else {
      _list.Draw(screen, area, focused);
    }
  }

  public override bool OnKey(ConsoleKeyInfo key) {
    if (key.Key == ConsoleKey.Tab) {
      // From the list to the information, and back with Shift+Tab; past them to the sidebar.
      Area to = Ui.IsBackTab(key) ? Area.List : Area.Info;
      if (_focus == to) {
        return false;
      }

      _focus = to;
      return true;
    }

    if (_focus == Area.Info) {
      if (key.Key == ConsoleKey.LeftArrow) {
        _focus = Area.List;
        return true;
      }

      return _info.OnKey(key);
    }

    if (key.Key == ConsoleKey.RightArrow) {
      _focus = Area.Info;
      return true;
    }

    return _list.OnKey(key);
  }

  #region The information

  /// Forgets what was read of the workspaces, which is read again when it is shown.
  private void Forget() {
    _generation++;
    _infos.Clear();
    _reading.Clear();
  }

  /// Reads what is shown of a workspace in the background, unless it is being read, or it was
  /// read and again is not set. A workspace other than the selected one is read with a client
  /// of its own.
  private void Read(WorkspaceEntry entry, bool again = false) {
    string path = entry.Path;
    if (entry.Missing || (!again && _infos.ContainsKey(path)) || !_reading.Add(path)) {
      return;
    }

    AppContext context = Context;
    LipClient client = _list.IsCurrent(entry) ? context.Client : context.ClientFor(path);
    IFileSystem fileSystem = context.FileSystem;
    int generation = _generation;
    void Done(Info info) {
      if (generation == _generation) {
        _reading.Remove(path);
        _infos[path] = info;
      }
    }

    // What was read is of the workspace at the path, whichever one is selected now.
    context.Background(
        () => ReadInfo(client, fileSystem, path),
        Done,
        ex => Done(new Info(null, ex.Message, null, null, false)),
        anyWorkspace: true);
  }

  private static async Task<Info> ReadInfo(LipClient client, IFileSystem fileSystem, string path) {
    IReadOnlyList<InstalledPackage> packages = await client.ListPackages();
    bool? restart = null;
    try {
      restart = await client.ConfigGet(ConfigService.RestartKey, workspace: true)
          == ConfigService.RestartOnFailure;
    }
    catch (Exception) {
      // The setting is said to be unknown.
    }

    ServerProperties? properties = null;
    try {
      if (await client.ReadConfigFile(ServerProperties.FileName) is { } text) {
        properties = ServerProperties.Parse(text);
      }
    }
    catch (Exception) {
      // The settings of the server are said to be unknown.
    }

    bool manifest = fileSystem.File.Exists(fileSystem.Path.Join(path, PackageFormat.FileName));
    return new Info(packages, null, restart, properties, manifest);
  }

  /// What the information pane says: of the row that adds a folder, one sentence; of a
  /// workspace, a line for each of what is known of it, "…" while it is read.
  private List<StyledLine> Lines(WorkspaceEntry? entry) {
    if (entry is null) {
      return [new StyledLine(_list.ActionDetail, Theme.Muted)];
    }

    string[] labels = [
      WorkspaceText.Path, WorkspaceText.Game, WorkspaceText.Loader, WorkspaceText.Mods,
      WorkspaceText.Dependencies, WorkspaceText.Server, WorkspaceText.AutoRestart,
      WorkspaceText.World, WorkspaceText.GameMode, WorkspaceText.Port, WorkspaceText.Manifest,
    ];
    int labelWidth = labels.Max(TextWidth.Of) + 2;
    StyledLine Line(string label, StyledLine value) {
      StyledLine line = new(label + new string(' ', labelWidth - TextWidth.Of(label)), Theme.Muted);
      line.Spans.AddRange(value.Spans);
      return line;
    }

    List<StyledLine> lines = [Line(WorkspaceText.Path, new StyledLine(entry.Path))];
    if (entry.Missing) {
      lines.Add(new StyledLine(WorkspacesText.MissingDetail, Theme.Warning));
      return lines;
    }

    _infos.TryGetValue(entry.Path, out Info? info);
    if (info?.Error is { } error) {
      lines.Add(new StyledLine($"{WorkspaceText.Unreadable}: {error}", Theme.Bad));
      lines.Add(Line(WorkspaceText.Server, ServerState(entry.Path)));
      return lines;
    }

    IReadOnlyList<InstalledPackage>? packages = info?.Packages;
    InstalledPackage? game = packages?.FirstOrDefault(p => p.IsGame);
    InstalledPackage? loader = packages?.FirstOrDefault(p => p.IsLoader);
    IReadOnlyList<InstalledPackage> mods =
        packages is null ? [] : InstalledPackage.Mods(packages);
    lines.AddRange([
      Line(WorkspaceText.Game, Value(
          info, game is null ? null : $"{game.Version} · {Build(game)}",
          WorkspaceText.NotInstalled)),
      Line(WorkspaceText.Loader, Value(
          info, loader is null ? null : $"{LoaderName(loader)} {loader.Version}",
          WorkspaceText.None)),
      Line(WorkspaceText.Mods, Value(info, $"{mods.Count(p => p.Explicit)}", "")),
      Line(WorkspaceText.Dependencies, Value(info, $"{mods.Count(p => !p.Explicit)}", "")),
      Line(WorkspaceText.Server, ServerState(entry.Path)),
      Line(WorkspaceText.AutoRestart, Value(
          info,
          info?.AutoRestart switch {
            true => WorkspaceText.On,
            false => WorkspaceText.Off,
            null => null,
          },
          WorkspaceText.Unreadable)),
      Line(WorkspaceText.World, Property(info, LevelNameKey)),
      Line(WorkspaceText.GameMode, Property(info, GameModeKey)),
      Line(WorkspaceText.Port, Property(info, PortKey)),
      Line(WorkspaceText.Manifest, Value(
          info, info?.Manifest == true ? WorkspaceText.Present : null, WorkspaceText.Absent)),
    ]);
    if (info is not null && game is null) {
      lines.Add(new StyledLine(WorkspaceText.NotSetUp, Theme.Muted));
    }

    return lines;
  }

  private static StyledLine Unknown => new("…", Theme.Muted);

  /// A value: unknown until the workspace is read, then the value, or what stands for none.
  private static StyledLine Value(Info? info, string? value, string none) =>
      info is null ? Unknown
          : value is null ? new StyledLine(none, Theme.Muted)
          : new StyledLine(value);

  /// A value of server.properties: "—" where the workspace has none.
  private static StyledLine Property(Info? info, string key) =>
      Value(info, info?.Properties?.Find(key)?.Value is { Length: > 0 } value ? value : null, "—");

  /// The build of the game: Linux for the variant "linux", Windows otherwise.
  private static string Build(InstalledPackage game) =>
      game.Variant == BedrockServer.LinuxVariant ? "Linux" : "Windows";

  /// The name of the loader: the last part of its repository.
  private static string LoaderName(InstalledPackage loader) =>
      loader.Identity.Split('#')[0].Split('/')[^1];

  /// Whether the server of the workspace runs, as the Server page says it, and since when; one
  /// that another lip runs is said to run, as the top bar says it.
  private StyledLine ServerState(string path) {
    WorkspaceServer? server = Context.Servers.Find(path);
    // A server that another lip runs is known to run, and no more.
    (string text, Style style) = server is not { Running: true } && Context.IsServerRunning(path)
        ? ("● " + CommonText.ServerRunning, Theme.Good)
        : ServerPage.State(server);
    return new StyledLine(text, style);
  }

  #endregion

  #region GitHub reachability

  /// Starts the check, once, unless github_proxy is configured or lip uses the automatic proxy
  /// (prot/lip-tui.1.scd, "GitHub reachability"); the interface goes on
  /// meanwhile. The check belongs to the start of the interface and not to a workspace, so
  /// another workspace being selected does not drop its result.
  private void CheckGithub() {
    if (Context.GithubProbe is not { } probe) {
      return;
    }

    LipClient client = Context.Client;
    Context.Background(
        // In mainland China, lip uses the automatic proxy, and does not check.
        async () => await client.GithubProxy() is null && client.AutomaticGithubProxy() is null
            ? await probe.Check(null)
            : null,
        failure => {
          if (failure is not null) {
            _githubFailure = failure;
            AskAboutGithubWhenIdle();
          }
        },
        // A failure of the check is no failure of the interface.
        ex => RunTrace.Write("github", "The GitHub check did not run: " + ex),
        anyWorkspace: true);
  }

  /// Asks the user about GitHub once nothing else is open, so that the question interrupts
  /// nothing.
  private void AskAboutGithubWhenIdle() {
    if (_githubHandover is { } handover) {
      if (Context.CurrentPage == PageId.Settings) {
        _githubHandover = null;
      } else if (Context.Idle) {
        // The page shown kept the user, so the Settings page never took over: ask again.
        _githubHandover = null;
        _githubFailure = handover;
      }
    }

    if (_githubFailure is not { } failure || !Context.Idle) {
      return;
    }

    _githubFailure = null;
    Context.Show(new GithubDialog(failure, answer => Answer(answer, failure)));
  }

  private void Answer(GithubAnswer answer, string failure) {
    switch (answer) {
      case GithubAnswer.Proxy:
        // The Settings page asks for the proxy, tests it and saves it. A page with unsaved
        // changes asks the user first, and may keep them.
        Context.Navigate(PageId.Settings, PageRequest.GithubProxy);
        if (Context.CurrentPage != PageId.Settings) {
          _githubHandover = failure;
        }

        break;
      case GithubAnswer.Direct:
        // As lip config set github_proxy "" does: configured, so lip does not ask again.
        LipClient client = Context.Client;
        bool started = Context.RunOperation(
            CommonText.ConnectDirectly,
            _ => client.ConfigSet(ConfigService.GithubProxyKey, ""),
            _ => Context.Toast(WorkspaceText.GithubDirectSaved, ToastKind.Good));
        if (!started) {
          // Another operation runs: the answer was not carried out, so ask again after it.
          _githubFailure = failure;
        }

        break;
    }
  }

  #endregion
}
