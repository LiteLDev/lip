using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Pages.GameConfig;
using Lip.Cli.Tui.Pages.ModConfig;
using Lip.Cli.Tui.Widgets;

namespace Lip.Cli.Tui.Pages.Config;

/// The Config page: the configuration files of the selected workspace (protocol/lip-tui.md,
/// "Configuration"). A list at the left has two groups: Game, with the properties, the
/// allowlist and the permissions of the server, and Mods, with the configuration files of the
/// installed mods. The right side edits the selected section: the game part with
/// GameConfigEditor, a file of a mod with ModConfigEditor, each with its own Save and Discard.
///
/// Esc goes back one level, from the editor to the list and from the list to the sidebar; Tab
/// goes round the sidebar, the list and the areas of the editor. In an area narrower than
/// WideWidth the page shows the side that has the focus.
public sealed class ConfigPage : Page {
  /// The narrowest area that shows the list and the editor side by side.
  private const int WideWidth = 72;

  /// What the indent of the rows of a group takes.
  private const string Indent = "  ";

  /// What a row of the list is.
  private enum RowKind {
    /// The heading of a group, which cannot be selected: Index 0 for Game, 1 for Mods.
    Heading,

    /// A section of the game part: Index is that of GameConfigEditor.
    Game,

    /// A configuration file of a mod, or a mod that has none: Index is that of the list of
    /// ModConfigEditor.
    Mod,

    /// The only row of Mods while the list of the files is read, cannot be read, or names
    /// no mod: Enter then opens the Marketplace.
    ModsPlaceholder,
  }

  private readonly record struct Row(RowKind Kind, int Index);

  /// The areas of the page that take the focus.
  private enum Area {
    Sections,
    Editor,
  }

  private readonly GameConfigEditor _game;
  private readonly ModConfigEditor _mod;
  private readonly ListView<Row> _list;
  private Area _area;
  // Whether a file of the mods is the section shown, and not a section of the game.
  private bool _modsActive;
  // The columns of the list, as last drawn.
  private int _listWidth = 24;

  public ConfigPage(AppContext context) : base(context) {
    _game = new GameConfigEditor(context, Shown);
    _mod = new ModConfigEditor(context, Shown);
    _list = new ListView<Row>(Render) { CanSelect = row => row.Kind != RowKind.Heading };
  }

  public override string Title => ConfigText.Title;

  public override bool CanLeave => !_game.Dirty && !_mod.Dirty;

  public override IReadOnlyList<Hint> Hints {
    get {
      Settle();
      if (_area == Area.Editor) {
        return _modsActive ? _mod.Hints : _game.Hints;
      }

      if (_list.Current.Kind == RowKind.ModsPlaceholder) {
        return _mod.NoMods ? [CommonText.HintMove, CommonText.HintSelect] : [CommonText.HintMove];
      }

      return [
        CommonText.HintMove,
        .. CanFocusEditor(rowsOnly: true) ? [CommonText.HintOpen] : (Hint[])[],
        .. CanFocusEditor(rowsOnly: false) ? [CommonText.HintNext] : (Hint[])[],
        .. _list.PageHints,
      ];
    }
  }

  /// Whether the page is the one shown.
  private bool Shown() => Context.CurrentPage == PageId.Config;

  public override void OnShown() {
    _game.OnShown();
    _mod.OnShown();
  }

  public override void OnHidden() => _game.OnHidden();

  public override void OnTick() => _game.OnTick();

  public override void OnWorkspaceChanged() {
    _game.OnWorkspaceChanged();
    _mod.OnWorkspaceChanged();
  }

  /// Asks about the changes of the game part, then about those of the open file of a mod.
  public override void ConfirmLeave(Action leave) =>
      _game.ConfirmDiscard(() => _mod.ConfirmDiscard(leave));

  /// Tab from the sidebar goes to the list, and Shift+Tab to the last area of the editor that
  /// takes keys.
  public override void OnTabIn(bool backward) =>
      _area = backward && TabInEditor(backward: true) ? Area.Editor : Area.Sections;

  #region Sections

  /// The rows of the list: the game group, then the mods group.
  private List<Row> Rows() {
    List<Row> rows = [new(RowKind.Heading, 0)];
    for (int section = 0; section < GameConfigEditor.SectionCount; section++) {
      rows.Add(new Row(RowKind.Game, section));
    }

    rows.Add(new Row(RowKind.Heading, 1));
    if (_mod.FileCount == 0) {
      rows.Add(new Row(RowKind.ModsPlaceholder, 0));
    } else {
      for (int file = 0; file < _mod.FileCount; file++) {
        rows.Add(new Row(RowKind.Mod, file));
      }
    }

    return rows;
  }

  /// Whether a row is that of the section shown.
  private bool IsActive(Row row) => row.Kind switch {
    RowKind.Game => !_modsActive && _game.Section == row.Index,
    RowKind.Mod => _modsActive && _mod.Selected == row.Index,
    RowKind.ModsPlaceholder => _modsActive,
    _ => false,
  };

  /// Shows the section of a row. Leaving a file of a mod, or the game part for the mods, with
  /// changes that are not saved asks first whether to save or discard them; the sections of
  /// the game are saved together, and moving between them keeps the changes.
  private void Choose(Row row) {
    if (IsActive(row)) {
      return;
    }

    void Apply() {
      _modsActive = row.Kind != RowKind.Game;
      if (row.Kind == RowKind.Game) {
        _game.Section = row.Index;
      } else if (row.Kind == RowKind.Mod && row.Index < _mod.FileCount) {
        _mod.Select(row.Index);
      }
    }

    if (_modsActive && _mod.Dirty) {
      _mod.ConfirmDiscard(Apply);
    } else if (!_modsActive && row.Kind != RowKind.Game && _game.Dirty) {
      _game.ConfirmDiscard(Apply);
    } else {
      Apply();
    }
  }

  #endregion

  #region Keys

  /// The rows are those of the files as they are now, the row of the section shown is
  /// selected, and the focus is on an area that can have it.
  private void Settle() {
    bool refocus = _mod.TakeRefocus();
    _list.Items = Rows();
    _list.Select(IsActive);
    if (refocus && _modsActive && _mod.FileCount > 0) {
      _area = Area.Editor;
    }

    if (_area == Area.Editor
        && !(_modsActive ? _mod.FileCount > 0 && _mod.Settle() : _game.Settle())) {
      _area = Area.Sections;
    }
  }

  /// Whether the editor has an area that takes keys: the rows, or the file, with rowsOnly;
  /// otherwise the buttons too.
  private bool CanFocusEditor(bool rowsOnly) =>
      _modsActive ? _mod.FileCount > 0 && _mod.Focusable
          : rowsOnly ? _game.EntriesFocusable : _game.Focusable;

  /// Gives the editor the focus; false when it has nothing that takes keys.
  private bool TabInEditor(bool backward, bool rowsOnly = false) {
    Settle();
    return _modsActive
        ? _mod.FileCount > 0 && _mod.TabIn(backward, rowsOnly)
        : _game.TabIn(backward, rowsOnly);
  }

  public override bool OnKey(ConsoleKeyInfo key) {
    Settle();
    return _area == Area.Editor ? EditorKey(key) : SectionsKey(key);
  }

  private bool SectionsKey(ConsoleKeyInfo key) {
    if (key.Key == ConsoleKey.Tab) {
      if (Ui.IsBackTab(key) || !TabInEditor(backward: false)) {
        return false;
      }

      _area = Area.Editor;
      return true;
    }

    if (_list.Current.Kind == RowKind.ModsPlaceholder
        && key.Key is ConsoleKey.Enter or ConsoleKey.Spacebar) {
      if (_mod.NoMods) {
        Context.Navigate(PageId.GetMods);
      }

      return true;
    }

    if (key.Key is ConsoleKey.Enter or ConsoleKey.RightArrow) {
      if (TabInEditor(backward: false, rowsOnly: true)) {
        _area = Area.Editor;
      }

      return true;
    }

    if (!_list.OnKey(key)) {
      return false;
    }

    // The row of the section shown stays selected until the section is changed.
    Row chosen = _list.Current;
    _list.Select(IsActive);
    Choose(chosen);
    return true;
  }

  private bool EditorKey(ConsoleKeyInfo key) {
    if (_modsActive ? _mod.OnKey(key) : _game.OnKey(key)) {
      return true;
    }

    // Shift+Tab, Esc and ← go back to the list; Tab goes on to the sidebar.
    if ((key.Key == ConsoleKey.Tab && Ui.IsBackTab(key))
        || key.Key is ConsoleKey.Escape or ConsoleKey.LeftArrow) {
      _area = Area.Sections;
      return true;
    }

    return false;
  }

  #endregion

  #region Drawing

  public override void Draw(ScreenBuffer screen, Rect area, bool focused) {
    if (area.Width < 20 || area.Height < 5) {
      return;
    }

    _game.TextAlone = area.Width < WideWidth;
    Settle();
    bool onList = _area == Area.Sections;
    if (area.Width >= WideWidth) {
      int widest = new[] {
        TextWidth.Of(ConfigText.Game),
        TextWidth.Of(ConfigText.Mods),
        Indent.Length + Enumerable.Range(0, GameConfigEditor.SectionCount)
            .Max(section => TextWidth.Of(GameConfigEditor.SectionName(section))) + 2,
        Indent.Length + Math.Max(_mod.WidestFile, TextWidth.Of(Placeholder().PlainText)),
      }.Max();
      int left = Math.Clamp(widest + 1, 16, area.Width * 2 / 5);
      DrawList(screen, new Rect(area.X, area.Y, left, area.Height), focused && onList);
      int bar = area.X + left + 1;
      for (int y = area.Y; y < area.Bottom; y++) {
        screen.Write(bar, y, "│", Theme.Border);
      }

      DrawEditor(
          screen, new Rect(bar + 2, area.Y, Math.Max(0, area.Right - bar - 2), area.Height),
          focused && !onList);
    } else if (!onList) {
      DrawEditor(screen, area, focused);
    } else {
      DrawNarrowList(screen, area, focused);
    }
  }

  /// Draws the list alone, where there is no room for the editor beside it: what the editor
  /// would say in place of the section is said below the list.
  private void DrawNarrowList(ScreenBuffer screen, Rect area, bool focused) {
    // While the server runs, the last row says that it may not see a change until it restarts.
    if (_modsActive && _mod.FileCount > 0 && Context.ServerRunning && area.Height > 3) {
      screen.WriteFit(
          area.X, area.Bottom - 1, area.Width, ModConfigText.MayNeedRestart, Theme.Warning);
      area = area.Shrink(bottom: 1);
    }

    if (Summary() is { } message && area.Height > 2) {
      DrawList(screen, area.Shrink(bottom: 2), focused);
      screen.WriteFit(area.X, area.Bottom - 1, area.Width, message, Theme.Muted);
    } else {
      DrawList(screen, area, focused);
    }
  }

  /// What the editor says in place of the section shown, such as that its file does not
  /// exist, for below the list where the editor is not shown beside it; null when it says
  /// nothing of the kind.
  private string? Summary() =>
      !_modsActive ? _game.Summary
      : _mod.FileCount > 0 ? _mod.Message
      : _mod.Error is { } error ? $"{ModConfigText.CannotList}: {error}"
      : _mod.NoMods ? ModConfigText.NoMods
      : null;

  private void DrawList(ScreenBuffer screen, Rect rect, bool focused) {
    _listWidth = rect.Width;
    _list.Draw(screen, rect, focused);
  }

  /// Draws the section shown in rect.
  private void DrawEditor(ScreenBuffer screen, Rect rect, bool focused) {
    if (!_modsActive) {
      _game.Draw(screen, rect, focused);
      return;
    }

    if (_mod.FileCount > 0) {
      _mod.Draw(screen, rect, focused);
      return;
    }

    (string text, Style style) =
        _mod.Error is { } error ? ($"{ModConfigText.CannotList}: {error}", Theme.Bad)
        : _mod.NoMods ? (ModConfigText.NoMods, Theme.Muted)
        : (CommonText.Loading, Theme.Muted);
    List<string> lines = TextWidth.Wrap(text, rect.Width);
    for (int i = 0; i < lines.Count && i < rect.Height; i++) {
      screen.Write(rect.X, rect.Y + i, lines[i], style, rect.Right);
    }
  }

  /// The only row of the mods while there is no file to list: the Marketplace when no mod is
  /// installed, otherwise what keeps the files from being listed.
  private StyledLine Placeholder() =>
      _mod.Error is not null ? new StyledLine(ModConfigText.CannotList, Theme.Bad)
      : _mod.NoMods ? new StyledLine(CommonText.GetMods + "…", Theme.Accent)
      : new StyledLine(CommonText.Loading, Theme.Muted);

  /// A row of the list: a heading, or a row of a group below its heading. The last column is
  /// that of the marks of the rows that are hidden.
  private StyledLine Render(Row row) {
    int room = Math.Max(1, _listWidth - Indent.Length - 1);
    return row.Kind switch {
      RowKind.Heading =>
          new StyledLine(row.Index == 0 ? ConfigText.Game : ConfigText.Mods, Theme.Strong),
      RowKind.Game => Indented(_game.SectionRow(row.Index)),
      RowKind.Mod when row.Index < _mod.FileCount => Indented(_mod.FileRow(row.Index, room)),
      _ => Indented(Placeholder()),
    };
  }

  private static StyledLine Indented(StyledLine line) {
    StyledLine indented = new(Indent);
    indented.Spans.AddRange(line.Spans);
    return indented;
  }

  #endregion
}
