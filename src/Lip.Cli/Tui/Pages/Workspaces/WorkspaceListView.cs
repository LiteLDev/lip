using System.IO.Abstractions;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Cli.Workspaces;

namespace Lip.Cli.Tui.Pages.Workspaces;

/// A workspace of the list, and whether its directory is missing.
public sealed record WorkspaceEntry(string Path, bool Missing);

/// The workspace list (protocol/lip-tui.md, "Workspaces") below the row that adds a folder,
/// which may be one that the folder browser creates: what the Workspace page and the workspace
/// picker show. Enter on a workspace offers to select it and to remove it from the list. A
/// workspace whose server runs, whichever lip runs it, says so. Nothing is installed here: the
/// Server page sets a workspace up.
public sealed class WorkspaceListView {
  // How many ticks pass between two readings of the list while it is shown: other interfaces
  // change it too.
  private const int TicksPerLoad = 8;

  private readonly Func<AppContext> _context;
  private readonly Action? _done;
  private readonly Action? _onCurrent;
  private readonly ListView<int> _actions;
  private readonly ListView<WorkspaceEntry> _list;
  private bool _onActions;
  private bool _selectCurrent = true;
  private bool _started;
  private bool _loading;
  private bool _loadAgain;
  private string? _loadError;
  private int _ticks;
  private int _rowWidth;

  /// context: the interface that shows the list, once it is shown. done: called once a
  /// workspace was selected or added, which the workspace picker closes on. onCurrent: called
  /// for Enter on the selected workspace, which is neither selected again nor removed.
  public WorkspaceListView(Func<AppContext> context, Action? done = null, Action? onCurrent = null) {
    _context = context;
    _done = done;
    _onCurrent = onCurrent;
    _actions = new ListView<int>(_ => new StyledLine(WorkspacesText.AddFolder, Theme.Accent)) {
      Items = [0],
    };
    _list = new ListView<WorkspaceEntry>(Row) { Empty = () => WorkspacesText.Empty };
  }

  private AppContext Context => _context();

  /// Whether the row that adds a folder, and not a workspace, has the focus; it always has
  /// while the list has no rows.
  public bool OnActions {
    get => _onActions || !_list.HasCurrent;
    set => _onActions = value;
  }

  /// The workspace that has the focus, or null while the row that adds a folder has it.
  public WorkspaceEntry? Current => OnActions ? null : _list.Current;

  /// How many rows the action row, the rule below it, and the list take where every workspace
  /// is shown.
  public int Rows => _actions.Items.Count + 1 + Math.Max(1, _list.Items.Count);

  /// Whether the list has a workspace.
  public bool HasRows => _list.HasCurrent;

  /// The keys that page through the list, while it has more rows than it shows.
  public IReadOnlyList<Hint> PageHints => _list.PageHints;

  /// The columns that the widest row of the list takes whole: the mark of the selected
  /// workspace, the path, the mark of its state, and the column of the marks of hidden rows.
  public int Widest =>
      _list.Items.Count == 0 ? 0
          : _list.Items.Max(e => 2 + TextWidth.Of(e.Path)
              + (Mark(e) is { Length: > 0 } mark ? TextWidth.Of(mark) + 2 : 0)) + 1;

  /// Reads the list the first time it is asked to.
  public void Start() {
    if (!_started) {
      _started = true;
      Load();
    }
  }

  /// Reads the list again every few ticks.
  public void OnTick() {
    if (++_ticks % TicksPerLoad == 0) {
      Load();
    }
  }

  /// Puts the focus on the selected workspace once the list is read again, and reads it.
  public void SelectCurrent() {
    _selectCurrent = true;
    _onActions = false;
    _started = true;
    Load();
  }

  /// Draws the action row, a rule, and the list.
  public void Draw(ScreenBuffer screen, Rect rect, bool focused) {
    if (rect.Height < 1 || rect.Width < 1) {
      return;
    }

    int actions = Math.Min(_actions.Items.Count, rect.Height);
    _actions.Draw(screen, new Rect(rect.X, rect.Y, rect.Width, actions), focused && OnActions);
    Rect list = new(rect.X, rect.Y + actions + 1, rect.Width, rect.Height - actions - 1);
    if (list.Height < 1) {
      return;
    }

    screen.Write(rect.X, list.Y - 1, new string('─', rect.Width), Theme.Border);
    // The last column is that of the marks of rows hidden above or below.
    _rowWidth = list.Width - 1;
    _list.Draw(screen, list, focused && !OnActions);
  }

  /// Handles a key: Enter adds a folder or opens the menu of a workspace, ↑ and ↓ move between
  /// the action row and the list. False for any other key, and for ↑ on the action row and ↓ on
  /// the last workspace.
  public bool OnKey(ConsoleKeyInfo key) {
    if (OnActions) {
      if (key.Key is ConsoleKey.Enter or ConsoleKey.Spacebar) {
        AddFolder(Context.Workspace);
        return true;
      }

      if (key.Key == ConsoleKey.DownArrow && _list.HasCurrent) {
        _list.Selected = 0;
        _onActions = false;
        return true;
      }

      return false;
    }

    if (key.Key is ConsoleKey.Enter or ConsoleKey.Spacebar) {
      OpenMenu(_list.Current);
      return true;
    }

    if (_list.OnKey(key)) {
      return true;
    }

    if (key.Key == ConsoleKey.UpArrow) {
      _onActions = true;
      return true;
    }

    return false;
  }

  /// What is said of the row that has the focus: one sentence for the action; the whole path
  /// of a workspace, and one sentence about its state.
  public List<string> Details(int width) {
    if (Current is not { } entry) {
      return TextWidth.Wrap(WorkspacesText.AddFolderDetail, width);
    }

    bool current = IsCurrent(entry);
    string state = entry.Missing ? WorkspacesText.MissingDetail
        : IsRunning(entry)
            ? current ? WorkspacesText.CurrentRunningDetail : WorkspacesText.RunningDetail
        : current ? WorkspacesText.CurrentDetail
        : "";
    return [TextWidth.FitEnd(entry.Path, width), TextWidth.Fit(state, width)];
  }

  /// Whether the workspace is the selected one. Both paths are in canonical form.
  public bool IsCurrent(WorkspaceEntry entry) =>
      WorkspaceList.PathComparer.Equals(entry.Path, Context.Workspace);

  /// The name of the directory at a path, or the path when it has none, as a root.
  public string Name(string path) =>
      Context.FileSystem.Path.GetFileName(path) is { Length: > 0 } name ? name : path;

  /// Reads the workspace list, and which of its directories are missing, in the background:
  /// one reading at a time, and once more after it when the list was asked for meanwhile.
  public void Load() {
    if (_loading) {
      _loadAgain = true;
      return;
    }

    _loading = true;
    AppContext context = Context;
    WorkspaceList workspaces = context.Workspaces;
    IFileSystem fileSystem = context.FileSystem;
    void Loaded(string? error) {
      _loading = false;
      if (error is not null && error != _loadError) {
        // Said once, not at every reading that fails the same way.
        context.Toast($"{WorkspacesText.ListUnreadable}: {error}", ToastKind.Bad);
      }

      _loadError = error;
      if (_loadAgain) {
        _loadAgain = false;
        Load();
      }
    }

    // The list is of no workspace: what was read of it counts whichever one is selected now.
    context.Background(
        () => Task.FromResult<IReadOnlyList<WorkspaceEntry>>([
          .. workspaces.Read().Select(p => new WorkspaceEntry(p, !fileSystem.Directory.Exists(p))),
        ]),
        entries => {
          Show(entries);
          Loaded(null);
        },
        ex => Loaded(ex.Message),
        anyWorkspace: true);
  }

  /// Shows the workspaces, keeping the focus on the workspace it is on, or putting it on the
  /// selected workspace when that was asked for.
  private void Show(IReadOnlyList<WorkspaceEntry> entries) {
    string? selected = _selectCurrent ? Context.Workspace
        : _list.HasCurrent ? _list.Current.Path : null;
    _list.Items = entries;
    if (selected is not null
        && _list.Select(e => WorkspaceList.PathComparer.Equals(e.Path, selected))) {
      _selectCurrent = false;
    }
  }

  private StyledLine Row(WorkspaceEntry entry) {
    bool current = IsCurrent(entry);
    string mark = Mark(entry);
    int room = _rowWidth - 2 - (mark.Length > 0 ? TextWidth.Of(mark) + 2 : 0);
    string path = TextWidth.FitEnd(entry.Path, room);
    StyledLine line = new StyledLine()
        .Add(current ? "● " : "  ", Theme.Good)
        .Add(path, current ? Theme.Strong : default);
    if (mark.Length > 0) {
      int gap = _rowWidth - 2 - TextWidth.Of(path) - TextWidth.Of(mark);
      line.Add(new string(' ', Math.Max(1, gap)))
          .Add(mark, entry.Missing ? Theme.Warning : Theme.Good);
    }

    return line;
  }

  /// What the row of a workspace says at its right: that its directory is missing, or that its
  /// server runs.
  private string Mark(WorkspaceEntry entry) =>
      entry.Missing ? WorkspacesText.Missing
          : IsRunning(entry) ? WorkspacesText.ServerRunning
          : "";

  /// Whether the server of the workspace runs (protocol/lip-tui.md, "Server"): one of this
  /// process, or one that another lip runs.
  private bool IsRunning(WorkspaceEntry entry) => Context.IsServerRunning(entry.Path);

  /// The action menu of a workspace: to select it, unless its directory is missing, and to
  /// remove it from the list. Enter on the selected workspace calls onCurrent instead.
  private void OpenMenu(WorkspaceEntry entry) {
    if (IsCurrent(entry)) {
      _onCurrent?.Invoke();
      return;
    }

    AppContext context = Context;
    List<MenuItem> items = [];
    if (!entry.Missing) {
      items.Add(new MenuItem(
          WorkspacesText.Switch, () => context.SwitchWorkspace(entry.Path, _done)));
    }

    items.Add(new MenuItem(WorkspacesText.Remove, () => Remove(entry.Path)));
    context.ShowMenu(Name(entry.Path), [.. items]);
  }

  /// Asks for a folder in a folder browser that starts at a folder, where [ New folder… ]
  /// creates one; adds it to the list and selects it.
  private void AddFolder(string start) {
    AppContext context = Context;
    context.Show(PathPicker.Folder(WorkspacesText.AddTitle, start, folder => {
      string? error;
      try {
        // The directory may be the selected workspace already, which changes nothing.
        if (context.AddWorkspace(folder, out error, Added)) {
          return;
        }
      }
      catch (Exception ex) when (ex is ArgumentException or NotSupportedException
          or IOException) {
        error = WorkspacesText.InvalidPath;
      }

      // The browser is back at the folder, below why it was not added.
      AddFolder(folder);
      context.Message(WorkspacesText.AddTitle, error!, Theme.Bad);
    }));
  }

  /// Once a folder was added and selected: the focus goes to it, and done is called.
  private void Added() {
    SelectCurrent();
    _done?.Invoke();
  }

  /// Removes a workspace other than the selected one from the list, once the user confirmed;
  /// no file in it changes.
  private void Remove(string path) {
    AppContext context = Context;
    context.Confirm(
        Name(path),
        WorkspacesText.RemoveQuestion,
        WorkspacesText.Remove,
        () => {
          WorkspaceList workspaces = context.Workspaces;
          if (workspaces.Same(path, context.Workspace)) {
            return;
          }

          context.Background(
              () => Task.Run(() => {
                workspaces.Remove(path);
                return true;
              }),
              _ => {
                context.Toast(WorkspacesText.Removed, ToastKind.Good);
                Load();
              },
              ex => context.Message(
                  Name(path), $"{CommonText.WorkspaceListUnwritable}: {ex.Message}",
                  Theme.Bad),
              anyWorkspace: true);
        });
  }
}
