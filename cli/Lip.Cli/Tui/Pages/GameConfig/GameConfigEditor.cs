using System.Text;
using Lip.Cli.Host;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;

namespace Lip.Cli.Tui.Pages.GameConfig;

/// The game part of the Config page: server.properties, allowlist.json and permissions.json of
/// the selected workspace (protocol/lip-tui.1.scd, "Configuration"), as three sections that the
/// list of the Config page picks from. The files are read when the page is shown, changed in
/// memory, and written only when the user saves. While the server of the workspace runs the
/// editor only shows them: nothing is changed, and nothing is saved.
///
/// The editor has two areas that take the focus, the rows of the section and the buttons
/// below them. A key that it does not take, such as Esc or ← on the rows, goes back to the
/// Config page, which gives the focus to its list.
public sealed partial class GameConfigEditor {
  /// The areas of the editor that take the focus.
  private enum Area {
    Entries,
    Buttons,
  }

  /// The sections, in the order of the list of the Config page.
  public const int PropertiesSection = 0;
  public const int AllowlistSection = 1;
  public const int PermissionsSection = 2;
  public const int SectionCount = 3;

  private const string ChangedMark = "*";

  // Whether the Config page is shown.
  private readonly Func<bool> _shown;
  // The rows of each section: the index of a property or of a player, AddRow for "Add player…".
  private readonly ListView<int>[] _lists;
  private readonly TextViewer _viewer = new();
  private readonly ButtonRow _buttons;
  // The files of the sections, in their order; null until they are read.
  private GameFile[]? _files;
  // The workspace that the files were read from.
  private string _workspace = "";
  private int _generation;
  private int _section;
  private Area _area;
  // Whether the focus came to the buttons from the rows, and not from the Config page.
  private bool _fromEntries;
  private GameFile? _viewed;
  // Whether the server ran since the files were read: it may have written them. Once it has
  // stopped they are read again, which _reloading says is under way.
  private bool _ranSince;
  private bool _reloading;
  // Whether the files were only shown when the focus was last settled.
  private bool _wasReadOnly;
  private int _nameWidth;
  private int _entryWidth;

  public GameConfigEditor(AppContext context, Func<bool> shown) {
    Context = context;
    _shown = shown;
    _lists = [
      new ListView<int>(RenderProperty) { Empty = () => GameConfigText.NoProperties },
      new ListView<int>(index => RenderPlayer(AllowlistSection, index)),
      new ListView<int>(index => RenderPlayer(PermissionsSection, index)),
    ];
    _buttons = new ButtonRow(
        new Button(() => CommonText.Save, () => Save()) { Enabled = () => Dirty && !ReadOnly },
        new Button(() => CommonText.Discard, AskToDiscard) { Enabled = () => Dirty });
  }

  /// The services of the interface.
  private AppContext Context { get; }

  /// The keys that the editor takes while it has the focus.
  public IReadOnlyList<Hint> Hints {
    get {
      Settle();
      return _area switch {
        Area.Entries when CurrentFile is { Editable: true } =>
            [CommonText.HintMove, .. EntryHints, CommonText.HintNext, .. CurrentList.PageHints],
        Area.Entries when CurrentFile is { } file && ReferenceEquals(_viewed, file)
            && _viewer.Scrollable => [
              CommonText.HintScroll, CommonText.HintNext, CommonText.HintPage,
              CommonText.HintEnds,
            ],
        Area.Entries => [CommonText.HintNext],
        // ↑ goes back to the rows when the focus came from them. While the server runs only
        // Discard can be chosen.
        _ => [
          .. ReadOnly ? (Hint[])[CommonText.HintSelect] : _buttons.Hints, CommonText.HintNext,
          .. _fromEntries && EntriesFocusable ? [CommonText.HintMove] : (Hint[])[],
        ],
      };
    }
  }

  /// Whether a file has changes that are not saved.
  public bool Dirty => _files?.Any(file => file.Editable && file.Dirty) == true;

  /// The section that is shown: one of PropertiesSection, AllowlistSection and
  /// PermissionsSection.
  public int Section {
    get => _section;
    set => _section = Math.Clamp(value, 0, SectionCount - 1);
  }

  /// Whether the files are only shown: the server of the workspace runs, and its files are
  /// not saved meanwhile (protocol/lip-tui.1.scd, "Configuration").
  private bool ReadOnly => Context.ServerRunning;

  private GameFile? CurrentFile => _files?[Section];

  private ListView<int> CurrentList => _lists[Section];

  /// Whether the rows of the section have something for the keys: rows, or text that
  /// scrolls.
  public bool EntriesFocusable =>
      CurrentFile is { } file
      && (file.Editable
          ? CurrentList.Items.Count > 0
          : file.Raw is not null
              && (TextAlone || !ReferenceEquals(_viewed, file) || _viewer.Scrollable));

  /// Whether the editor is shown only while it has the focus, where there is no room for it
  /// beside the list: the text of a file that lip cannot read is then seen only with the
  /// focus, so it takes the focus even when all of it fits.
  public bool TextAlone { get; set; }

  /// What the section says in place of its rows, or about them, in one line: that its file
  /// does not exist, that lip cannot read it, or that the server runs; null otherwise.
  public string? Summary =>
      CurrentFile switch {
        null => null,
        { Missing: true } file => GameConfigText.Missing(file.Name),
        { Editable: false } file => GameConfigText.Unreadable(file.Name),
        _ when ReadOnly => GameConfigText.StopToEdit,
        _ => null,
      };

  /// Whether the editor has an area that Tab can give the focus to: the rows, or the buttons
  /// while there are changes.
  public bool Focusable => EntriesFocusable || Dirty;

  /// The name of a section, for the list of the Config page.
  public static string SectionName(int section) => section switch {
    PropertiesSection => GameConfigText.Properties,
    AllowlistSection => GameConfigText.Allowlist,
    _ => GameConfigText.Permissions,
  };

  /// The row of a section in the list of the Config page: its name, marked while its file
  /// has changes that are not saved.
  public StyledLine SectionRow(int section) {
    StyledLine line = new(SectionName(section));
    if (_files?[section] is { Editable: true, Dirty: true }) {
      line.Add(" " + ChangedMark, Theme.Accent);
    }

    return line;
  }

  /// Called when the Config page is shown: the files are read.
  public void OnShown() => Load();

  /// Called when another page is shown: the files are forgotten.
  public void OnHidden() => Drop();

  public void OnWorkspaceChanged() {
    // Changes are kept when it is still their workspace, such as after another page's
    // operation; the shell asked about them before it selected another one.
    if (Dirty && Context.Workspaces.Same(_workspace, Context.Workspace)) {
      return;
    }

    Drop();
    RefreshEntries();
    if (_shown()) {
      Load();
    }
  }

  /// Once the server has stopped, the files are read again unless they have changes: the
  /// server may have written them while it ran.
  public void OnTick() {
    if (_files is null) {
      return;
    }

    if (ReadOnly) {
      _ranSince = true;
      return;
    }

    // A dialog may hold the files that are shown: they are read once it has closed.
    if (!_ranSince || _reloading || !Context.Idle) {
      return;
    }

    if (Dirty || !_shown()) {
      // Saving asks before it overwrites what the server wrote.
      _ranSince = false;
      return;
    }

    _reloading = true;
    Load(keep: true);
  }

  /// Gives the editor the focus from the list of the Config page. Tab, or Enter with
  /// rowsOnly, goes to the rows, or to the buttons when there are none; Shift+Tab goes to the
  /// last area that takes keys: the buttons while there are changes, otherwise the rows.
  /// False when no area can have the focus.
  public bool TabIn(bool backward, bool rowsOnly = false) {
    bool toButtons = Dirty && !rowsOnly && (backward || !EntriesFocusable);
    if (!toButtons && !EntriesFocusable) {
      return false;
    }

    _area = toButtons ? Area.Buttons : Area.Entries;
    _fromEntries = toButtons && EntriesFocusable;
    return true;
  }

  /// Asks whether to save or discard the changes, and calls then once they are saved or
  /// discarded. Without changes, calls then at once.
  public void ConfirmDiscard(Action then) {
    if (!Dirty) {
      then();
      return;
    }

    IEnumerable<StyledLine> names = (_files ?? [])
        .Where(file => file.Editable && file.Dirty)
        .Select(file => new StyledLine(file.Name, Theme.Muted));
    void DiscardAndGoOn() {
      Drop();
      int dropped = _generation;
      then();
      // Still shown, as when the user then does not quit or only picked another section, and
      // nothing read the files again, as another workspace does.
      if (_shown() && dropped == _generation) {
        Load();
      }
    }

    if (ReadOnly) {
      // The changes cannot be saved now: they are discarded, or the user stays.
      Context.Show(new ConfirmDialog(
          CommonText.UnsavedTitle,
          [new StyledLine(GameConfigText.CannotSaveNow, Theme.Warning), .. names],
          [CommonText.Discard, CommonText.Cancel],
          choice => {
            if (choice == 0) {
              DiscardAndGoOn();
            }
          }) { Selected = 1 });
      return;
    }

    Context.Show(new ConfirmDialog(
        CommonText.UnsavedTitle, [new StyledLine(CommonText.UnsavedQuestion), .. names],
        [CommonText.Save, CommonText.Discard, CommonText.Cancel],
        choice => {
          switch (choice) {
            case 0:
              Save(then);
              break;
            case 1:
              DiscardAndGoOn();
              break;
          }
        }));
  }

  #region Reading and writing

  /// Forgets the files, and whatever is still being read of them. The rows stay until the
  /// files are read again, so that the selection does.
  private void Drop() {
    _files = null;
    _viewed = null;
    _ranSince = false;
    _reloading = false;
    _generation++;
  }

  /// Forgets the files and reads the three of them again in the background; until then the
  /// page shows none, so that nothing is edited that is not what the files hold. With keep,
  /// the files stay as they are shown until they are read, and what was read is dropped when
  /// the user changed them, or opened a dialog about them, meanwhile.
  private void Load(bool keep = false) {
    if (keep) {
      _generation++;
    } else {
      Drop();
    }

    int generation = _generation;
    // The server may write the files after they are read here, until it has stopped.
    bool ran = ReadOnly;
    LipWorkspace client = Context.Client;
    string workspace = Context.Workspace;
    Context.Background(
        async () => new GameFile[] {
          await ReadProperties(client),
          await ReadPlayers(client, PlayerListFile.AllowlistFileName),
          await ReadPlayers(client, PlayerListFile.PermissionsFileName),
        },
        files => {
          if (generation != _generation) {
            return;
          }

          if (keep) {
            _reloading = false;
            if (Dirty || !Context.Idle) {
              return;
            }
          }

          _files = files;
          _workspace = workspace;
          _viewed = null;
          _ranSince = ran;
          RefreshEntries();
        });
  }

  private static async Task<GameFile> ReadProperties(LipWorkspace client) {
    try {
      return new PropertiesFile(await ReadWorkspaceFile(client, PropertiesFile.FileName), null);
    }
    catch (Exception ex) {
      return new PropertiesFile(null, ex.Message);
    }
  }

  private static async Task<GameFile> ReadPlayers(LipWorkspace client, string name) {
    try {
      return new PlayerListFile(name, await ReadWorkspaceFile(client, name), null);
    }
    catch (Exception ex) {
      return new PlayerListFile(name, null, ex.Message);
    }
  }

  private static async Task<string?> ReadWorkspaceFile(LipWorkspace client, string name) {
    string full = client.FileSystem.Path.Join(client.WorkspaceRoot, name);
    if (!client.FileSystem.File.Exists(full)) {
      return null;
    }

    UTF8Encoding strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    return strict.GetString(await client.FileSystem.File.ReadAllBytesAsync(full));
  }

  private static async Task WriteWorkspaceFile(LipWorkspace client, string name, string text) {
    string full = client.FileSystem.Path.Join(client.WorkspaceRoot, name);
    string temp = full + ".tmp";
    await client.FileSystem.File.WriteAllBytesAsync(temp, Encoding.UTF8.GetBytes(text));
    try {
      client.FileSystem.File.Move(temp, full, overwrite: true);
    }
    catch {
      try {
        client.FileSystem.File.Delete(temp);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
      }

      throw;
    }
  }

  /// Writes the files that have changes, then calls then. A file that was written is saved
  /// even when one after it fails. When a file is no longer what was read, nothing is written
  /// unless overwrite is set: the user is asked first. While the server runs nothing is
  /// written, and the changes stay.
  private void Save(Action? then = null, bool overwrite = false) {
    List<(GameFile File, string Text)> changed = [
      .. (_files ?? [])
          .Where(file => file.Editable && file.Dirty)
          .Select(file => (file, file.Serialize())),
    ];
    if (changed.Count == 0) {
      then?.Invoke();
      return;
    }

    // The files of the server are not saved while it runs (protocol/lip-tui.1.scd,
    // "Configuration").
    if (Context.RefuseWhileServerRuns(GameConfigText.SaveTitle)) {
      return;
    }

    LipWorkspace client = Context.Client;
    AppContext context = Context;
    string workspace = Context.Workspace;
    List<(GameFile File, string Text)> written = [];
    List<string> conflicts = [];
    bool runs = false;
    Context.RunOperation(
        GameConfigText.SaveTitle,
        async _ => {
          try {
            // The server may have started since the interface last looked: it is looked for
            // again here, off the thread of the interface, before anything is written.
            runs = context.ServerRunsNow(workspace);
            if (runs) {
              return;
            }

            foreach (GameFile file in overwrite ? [] : changed.Select(change => change.File)) {
              if (await ReadNow(client, file.Name) != (true, file.Source)) {
                conflicts.Add(file.Name);
              }
            }

            if (conflicts.Count > 0) {
              return;
            }

            foreach ((GameFile file, string text) in changed) {
              runs = context.ServerRunsNow(workspace);
              if (runs) {
                return;
              }

              await WriteWorkspaceFile(client, file.Name, text);
              written.Add((file, text));
            }
          }
          finally {
            Context.Post(() => {
              foreach ((GameFile file, string text) in written) {
                file.MarkSaved(text);
              }

              RefreshEntries();
            });
          }
        },
        _ => {
          if (runs) {
            Context.Message(GameConfigText.SaveTitle, CommonText.StopServerFirst, Theme.Warning);
            return;
          }

          if (conflicts.Count > 0) {
            Context.Show(new ConfirmDialog(
                GameConfigText.SaveTitle,
                [
                  new StyledLine(CommonText.ChangedOnDisk),
                  .. conflicts.Select(name => new StyledLine(name, Theme.Muted)),
                ],
                [CommonText.Overwrite, CommonText.Cancel],
                choice => {
                  if (choice == 0) {
                    Save(then, overwrite: true);
                  }
                }) { Selected = 1 });
            return;
          }

          Context.Toast(CommonText.Saved, ToastKind.Good);
          then?.Invoke();
        });
  }

  /// The text of a file now, null when it does not exist; not Read when it cannot be read.
  private static async Task<(bool Read, string? Text)> ReadNow(LipWorkspace client, string name) {
    try {
      return (true, await ReadWorkspaceFile(client, name));
    }
    catch (Exception) {
      return (false, null);
    }
  }

  private void AskToDiscard() =>
      Context.Confirm(
          CommonText.DiscardTitle, CommonText.DiscardQuestion, CommonText.Discard, () => Load());

  /// The rows of the sections are those of the files as they are now.
  private void RefreshEntries() {
    for (int section = 0; section < _lists.Length; section++) {
      _lists[section].Items = _files?[section] switch {
        PropertiesFile { Editable: true } properties =>
            [.. Enumerable.Range(0, properties.Entries.Count)],
        PlayerListFile { Editable: true } players =>
            [AddRow, .. Enumerable.Range(0, players.Players.Count)],
        _ => [],
      };
    }
  }

  #endregion

  #region Keys

  /// Handles a key while the editor has the focus; false when it does not take it. Esc and ←
  /// on the rows, ↑ and Esc on the buttons that the focus came to from the list, Tab past the
  /// buttons and Shift+Tab past the rows are left to the Config page.
  public bool OnKey(ConsoleKeyInfo key) {
    if (!Settle()) {
      return false;
    }

    if (key.Key == ConsoleKey.Tab) {
      return Ui.IsBackTab(key) ? PreviousArea() : ToButtons();
    }

    if (_area == Area.Entries) {
      if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.Escape) {
        return false;
      }

      if (CurrentFile is not { Editable: true }) {
        return CurrentFile is { } shown && ReferenceEquals(_viewed, shown)
            && _viewer.OnKey(key);
      }

      if (CurrentList.OnKey(key)) {
        return true;
      }

      return key.Key switch {
        ConsoleKey.Enter => Act(space: false),
        ConsoleKey.Spacebar => Act(space: true),
        ConsoleKey.DownArrow => ToButtons(),
        _ => false,
      };
    }

    if (_buttons.OnKey(key)) {
      return true;
    }

    // ↑ and Esc go back to the rows when the focus came to the buttons from them.
    if (key.Key is ConsoleKey.UpArrow or ConsoleKey.Escape && _fromEntries && EntriesFocusable) {
      _area = Area.Entries;
      return true;
    }

    return false;
  }

  /// Puts the focus on an area that can have it: the buttons only while there are changes,
  /// the rows only while there are any. False when neither can have it: the Config page then
  /// takes the focus back.
  public bool Settle() {
    // Once the server has stopped Save is chosen again, which could not be while it ran;
    // not under the hands of the user, while the buttons have the focus.
    bool readOnly = ReadOnly;
    if (_wasReadOnly && !readOnly && _area != Area.Buttons) {
      _buttons.Selected = 0;
    }

    _wasReadOnly = readOnly;
    if (_area == Area.Buttons && !Dirty) {
      _area = Area.Entries;
    }

    // While the files are read again the focus waits where it is.
    return _files is null || EntriesFocusable || _area == Area.Buttons;
  }

  private bool PreviousArea() {
    if (_area == Area.Buttons && EntriesFocusable) {
      _area = Area.Entries;
      return true;
    }

    return false;
  }

  /// Gives the buttons the focus; false when they are disabled, or have it.
  private bool ToButtons() {
    if (_area == Area.Buttons || !Dirty) {
      return false;
    }

    _fromEntries = true;
    _area = Area.Buttons;
    return true;
  }

  #endregion

  #region Drawing

  /// Draws the section in area: its rows, and the buttons below them. focused: whether the
  /// editor takes the keys.
  public void Draw(ScreenBuffer screen, Rect area, bool focused) {
    if (area.Width < 8 || area.Height < 4) {
      return;
    }

    Settle();
    Rect body = area.Shrink(bottom: 2);
    screen.Write(area.X, body.Bottom, new string('─', area.Width), Theme.Border);
    DrawEntries(screen, body, focused && _area == Area.Entries);

    int row = area.Bottom - 1;
    int x = _buttons.Draw(screen, area.X, row, focused && _area == Area.Buttons, area.Right);
    // While the server runs the note says why nothing can be changed, or saved.
    (string note, Style style) = !ReadOnly ? (GameConfigText.AppliesOnStart, Theme.Muted)
        : Dirty ? (GameConfigText.StopToSave, Theme.Warning)
        : (GameConfigText.StopToEdit, Theme.Warning);
    if (area.Right - x - 1 >= TextWidth.Of(note)) {
      screen.Write(area.Right - TextWidth.Of(note), row, note, style);
    } else {
      screen.WriteFit(x + 1, row, area.Right - x - 1, note, style);
    }
  }

  private void DrawEntries(ScreenBuffer screen, Rect rect, bool focused) {
    if (rect.Width < 4) {
      return;
    }

    if (CurrentFile is not { } file) {
      screen.WriteFit(rect.X, rect.Y, rect.Width, CommonText.Loading, Theme.Muted);
      return;
    }

    if (!file.Editable) {
      DrawUneditable(screen, rect, file);
      return;
    }

    // The details of the selected row have the same rows whatever it is, so that the list
    // does not move as the selection does.
    int detailRows = Math.Clamp(rect.Height * 2 / 5, 3, 8);
    Rect list = rect.Shrink(bottom: detailRows + 1);
    _entryWidth = rect.Width;
    _nameWidth = NameWidth(file, rect.Width);
    CurrentList.Draw(screen, list, focused);
    screen.Write(rect.X, list.Bottom, new string('─', rect.Width), Theme.Border);
    List<StyledLine> details = Details(file, rect.Width);
    for (int i = 0; i < details.Count && i < detailRows; i++) {
      screen.Write(rect.X, list.Bottom + 1 + i, details[i], rect.Right);
    }
  }

  /// A file that does not exist, or that lip cannot read: why, and its text when there is any.
  private void DrawUneditable(ScreenBuffer screen, Rect rect, GameFile file) {
    List<StyledLine> lines = [];
    if (file.Missing) {
      lines.AddRange(TextWidth.Wrap(GameConfigText.Missing(file.Name), rect.Width)
          .Select(line => new StyledLine(line, Theme.Muted)));
    } else {
      lines.AddRange(TextWidth.Wrap(GameConfigText.Unreadable(file.Name), rect.Width)
          .Select(line => new StyledLine(line, Theme.Warning)));
      lines.AddRange(TextWidth.Wrap(file.Problem ?? "", rect.Width)
          .Select(line => new StyledLine(line, Theme.Muted)));
    }

    int y = rect.Y;
    foreach (StyledLine line in lines.Take(Math.Max(1, rect.Height / 2))) {
      screen.Write(rect.X, y++, line, rect.Right);
    }

    if (file.Raw is not { } raw) {
      return;
    }

    if (!ReferenceEquals(_viewed, file)) {
      _viewed = file;
      _viewer.SetText(raw);
      _viewer.ScrollToStart();
    }

    screen.Write(rect.X, y, new string('─', rect.Width), Theme.Border);
    _viewer.Draw(screen, rect.Shrink(top: y + 1 - rect.Y));
  }

  /// The text in exactly width columns: cut with an ellipsis, or followed by spaces.
  private static string Pad(string text, int width) {
    string fit = TextWidth.Fit(text, width);
    return fit + new string(' ', Math.Max(0, width - TextWidth.Of(fit)));
  }

  #endregion
}
