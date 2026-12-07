using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Core.Config;
using Lip.Core.Json;
using Lip.Core.PublicApi;

namespace Lip.Cli.Tui.Pages.ModConfig;

/// The mod part of the Config page: the configuration files of the installed mods
/// (protocol/lip-tui.md, "Configuration"). The list of the Config page picks a file; the editor
/// shows it. A JSON file is edited as a tree, in memory, and written only when the user saves
/// it; any other file, and a JSON file that cannot be read, is only shown. The files are edited
/// and saved while the server runs too; the editor then says that a change may need a restart.
/// The server and the mods write these files themselves: a file that changed on the disk since
/// it was read is saved only once the user said to overwrite it.
///
/// The editor has two areas that take the focus, the file and the buttons below it. A key
/// that it does not take, such as Esc or ← on the top level of the file, goes back to the
/// Config page, which gives the focus to its list.
public sealed class ModConfigEditor {
  /// What saving a file came to.
  private enum Saved {
    Written,
    Gone,
    Changed,
  }

  /// A configuration file of a mod, or a mod that has none.
  private sealed record FileItem(string Mod, string? Path, string Name) {
    public string Label => Path is null ? Mod : $"{Mod} · {Name}";
  }

  private enum Area {
    Document,
    Buttons,
  }

  // Whether the Config page is shown.
  private readonly Func<bool> _shown;
  // The files, of which the selected one is the one shown or being read.
  private readonly ListView<FileItem> _files;
  private readonly ListView<TreeRow> _rows;
  private readonly TextViewer _viewer = new();
  private readonly ButtonRow _buttons;
  private Area _focus;
  private bool _loaded;
  private string? _error;
  private string _workspace;
  // What tells the answer of the newest reading of the list, and of a file, from an older one.
  private int _load;
  private int _read;
  // The file that is shown or being read, and its text when it was read.
  private FileItem? _open;
  private string? _text;
  // What is shown of the file: a tree, or a note above its text, or a line in place of it.
  private JsonTree? _tree;
  private Func<string>? _note;
  private Func<string>? _message;
  // Whether the file that is read again takes the focus once it is shown, and whether it took
  // it, which the Config page has not seen yet.
  private bool _refocus;
  private bool _refocused;
  // The columns of the names and of the values of the tree, as last drawn.
  private int _nameWidth = 12;
  private int _valueWidth = 40;

  public ModConfigEditor(AppContext context, Func<bool> shown) {
    Context = context;
    _shown = shown;
    _workspace = context.Workspace;
    _files = new ListView<FileItem>(item => new StyledLine(item.Label));
    _rows = new ListView<TreeRow>(Row);
    _buttons = new ButtonRow(
        new Button(() => CommonText.Save, () => Save()) { Enabled = () => Dirty },
        new Button(() => CommonText.Discard, AskDiscard) { Enabled = () => Dirty });
  }

  /// The services of the interface.
  private AppContext Context { get; }

  /// Whether the open file has changes that are not saved.
  public bool Dirty => _tree?.Dirty == true;

  /// Whether the list of the files was read.
  public bool Loaded => _loaded;

  /// Why the list of the files cannot be read, or null.
  public string? Error => _error;

  /// How many rows the list of the files has: one for each file, and one for each mod that
  /// has none.
  public int FileCount => _files.Items.Count;

  /// The index of the file that is shown.
  public int Selected => _files.Selected;

  /// Whether the list was read and names no mod: none is installed, or none that keeps files
  /// in a directory of its own.
  public bool NoMods => _loaded && _error is null && _files.Items.Count == 0;

  /// Whether the open file has something that takes keys: a tree, or text that scrolls.
  public bool Focusable => _tree is not null || _note is not null;

  /// What stands in place of the open file, such as that its mod has none; null when it is
  /// shown.
  public string? Message => _message?.Invoke();

  /// The keys that the editor takes while it has the focus.
  public IReadOnlyList<Hint> Hints {
    get {
      Settle();
      if (_focus == Area.Buttons) {
        // ↑ goes back to the file.
        return [.. _buttons.Hints, CommonText.HintNext, CommonText.HintMove];
      }

      if (_tree is null) {
        return _viewer.Scrollable
            ? [CommonText.HintScroll, CommonText.HintNext, CommonText.HintPage, CommonText.HintEnds]
            : [CommonText.HintNext];
      }

      List<Hint> hints = [CommonText.HintMove];
      if (_rows.HasCurrent) {
        TreeRow row = _rows.Current;
        if (row.Kind == TreeRowKind.Add) {
          hints.Add(CommonText.HintSelect);
        } else if (row.ReadOnly) {
          // Nothing changes the row.
        } else if (row.Kind == TreeRowKind.Element) {
          hints.Add(CommonText.HintActions);
          if (row.IsBoolean) {
            hints.Add(CommonText.HintToggle);
          }
        } else if (row.IsContainer) {
          hints.Add(CommonText.HintOpen);
        } else if (row.IsBoolean) {
          hints.Add(CommonText.HintToggleEither);
        } else {
          hints.Add(CommonText.HintEdit);
        }
      }

      hints.Add(CommonText.HintNext);
      hints.AddRange(_rows.PageHints);
      return hints;
    }
  }

  /// Called when the Config page is shown. An edited file stays as it is; anything else is
  /// read again, since the server and the mods write these files.
  public void OnShown() {
    if (!Dirty) {
      Load();
    }
  }

  public void OnWorkspaceChanged() {
    if (Context.Workspaces.Same(_workspace, Context.Workspace)) {
      // An operation changed the workspace: the files are listed again, and the one shown
      // stays shown.
      if (!Dirty && _shown()) {
        Load();
      }

      return;
    }

    _workspace = Context.Workspace;
    _load++;
    _read++;
    _files.Items = [];
    _loaded = false;
    _error = null;
    _open = null;
    _text = null;
    ClearDocument();
    _focus = Area.Document;
    if (_shown()) {
      Load();
    }
  }

  /// Asks whether to save or discard the changes of the open file, and calls then once they
  /// are saved or discarded. Without changes, calls then at once.
  public void ConfirmDiscard(Action then) => AskUnsaved(then);

  /// Gives the editor the focus from the list of the Config page: Tab, or Enter with
  /// fileOnly, goes to the file, and Shift+Tab to the last area that takes keys. False when
  /// the file has nothing that takes keys.
  public bool TabIn(bool backward, bool fileOnly = false) {
    if (!Focusable) {
      return false;
    }

    _focus = backward && !fileOnly && Dirty ? Area.Buttons : Area.Document;
    return true;
  }

  /// Shows the file at index of the list of the files. The changes of the file that was shown
  /// are dropped: ConfirmDiscard asks about them first.
  public void Select(int index) {
    if (index == _files.Selected && _open is not null && _open == _files.Current) {
      return;
    }

    _files.Selected = index;
    _focus = Area.Document;
    Open(_files.HasCurrent ? _files.Current : null);
  }

  /// Whether the open file took the focus once it was read again, since this was last asked.
  public bool TakeRefocus() {
    bool refocused = _refocused;
    _refocused = false;
    return refocused;
  }

  #region Reading

  /// Reads the list of the files in the background.
  private void Load() {
    int load = ++_load;
    LipClient client = Context.Client;
    Context.Background(
        () => client.ListModConfigs(),
        mods => {
          if (load == _load) {
            ListRead([.. mods.SelectMany(Items)], null);
          }
        },
        exception => {
          if (load == _load) {
            ListRead([], exception.Message);
          }
        });
  }

  /// The rows of a mod: one for each of its files, or one for the mod when it has none.
  private static IEnumerable<FileItem> Items(Lip.Core.Config.ModConfig mod) {
    if (mod.Files.Count == 0) {
      return [new FileItem(mod.ModName, null, "")];
    }

    string prefix = $"mods/{mod.ModName}/";
    return mod.Files.Select(file => new FileItem(
        mod.ModName, file,
        file.StartsWith(prefix, StringComparison.Ordinal) ? file[prefix.Length..] : file));
  }

  private void ListRead(IReadOnlyList<FileItem> items, string? error) {
    if (error is not null && Dirty) {
      // The file that is edited stays reachable, so that it can be saved.
      return;
    }

    FileItem? open = _open;
    _files.Items = items;
    _error = error;
    _loaded = true;
    if (open is not null && _files.Select(item => item == open)) {
      // The file that was shown stays shown, with what it holds now unless it is edited.
      if (!Dirty) {
        Open(_files.Current, keep: true);
      }

      return;
    }

    if (Dirty) {
      return;
    }

    if (!_files.Select(item => item.Path is not null)) {
      _files.Selected = 0;
    }

    Open(_files.HasCurrent ? _files.Current : null);
  }

  /// Shows a file, reading it in the background. With keep, what is shown of it stays until
  /// its text is read, and after that when the text is the same.
  private void Open(FileItem? item, bool keep = false) {
    int read = ++_read;
    if (item != _open) {
      _refocus = false;
    }

    _open = item;
    if (item?.Path is not { } path) {
      _text = null;
      ClearDocument();
      _message = item is null ? null : () => ModConfigText.NoFile;
      return;
    }

    if (!keep) {
      _text = null;
      ClearDocument();
      _message = () => CommonText.Loading;
    }

    LipClient client = Context.Client;
    Context.Background(
        () => client.ReadConfigFile(path),
        text => {
          // What is shown stays when it is edited, when a dialog about it is open, and when
          // the file holds what it held.
          if (read != _read || Dirty
              || (keep && (!Context.Idle || (text is not null && text == _text)))) {
            return;
          }

          Show(path, text);
        },
        exception => {
          if (read == _read && !Dirty) {
            _refocus = false;
            _text = null;
            ClearDocument();
            _message = () => $"{ModConfigText.CannotRead}: {exception.Message}";
          }
        });
  }

  /// Shows the text of the file at path, a JSON or TOML file, as a tree; one that cannot be
  /// read so, as it is.
  private void Show(string path, string? text) {
    ClearDocument();
    _text = text;
    bool refocus = _refocus;
    _refocus = false;
    if (text is null) {
      _message = () => ModConfigText.Gone;
      return;
    }

    if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
      try {
        ShowTree(new JsonTree(JsonConfigFile.Parse(text)), path, text, refocus);
        return;
      }
      catch (JsonException exception) {
        // What the JSON reader says, which names the line, follows in English.
        string why = exception.Message;
        _note = () => $"{ModConfigText.InvalidJson} {why}";
      }
    } else {
      // Every other configuration file is a TOML file.
      try {
        ShowTree(new JsonTree(TomlConfigFile.Parse(text)), path, text, refocus);
        return;
      }
      catch (TomlFormatException exception) {
        // What the TOML reader says follows in English.
        string why = exception.Message;
        _note = () => $"{ModConfigText.InvalidToml} {why}";
      }
    }

    _viewer.SetText(text.TrimStart('﻿'));
    _viewer.ScrollToStart();
  }

  private void ShowTree(JsonTree tree, string path, string text, bool refocus) {
    _tree = tree;
    JsonNode value = tree.Value.DeepClone();
    tree.SchemaMember = ConfigSchema.WrittenReference(path, text, value, out bool member)
        is not null && member;
    LoadSchema(tree, path, text, value);
    _rows.Items = tree.Rows();
    _rows.Selected = 0;
    if (refocus) {
      _focus = Area.Document;
      _refocused = true;
    }
  }

  /// Loads the schema of the file of a tree in the background, and gives it to the tree when
  /// it is still the one shown; one that cannot be used is not, and a toast says why.
  private void LoadSchema(JsonTree tree, string path, string text, JsonNode value) {
    LipClient client = Context.Client;
    Context.Background(
        () => client.LoadConfigSchema(path, text, value),
        schema => {
          if (ReferenceEquals(tree, _tree) && schema is not null) {
            tree.Schema = schema;
            _rows.Items = tree.Rows();
          }
        },
        exception => {
          if (ReferenceEquals(tree, _tree)) {
            Context.Toast(ModConfigText.SchemaNotUsed(exception.Message), ToastKind.Warning);
          }
        });
  }

  /// Takes a change of the tree that the schema allows; one that it does not is not taken, and
  /// a toast says why.
  private bool Allowed(JsonTree tree, string location, Action<JsonNode> change) {
    if (tree.Rejects(location, change) is not { } why) {
      return true;
    }

    Context.Toast(ModConfigText.SchemaRejects(why), ToastKind.Bad);
    return false;
  }

  /// Applies to the copy of a level what Set does to a row of it.
  private static void SetIn(JsonNode level, TreeRow row, JsonNode? value) {
    switch (level) {
      case JsonObject o when row.Kind == TreeRowKind.Member:
        o[row.Name] = value?.DeepClone();
        break;
      case JsonArray a when row.Kind == TreeRowKind.Element && row.Index < a.Count:
        a[row.Index] = value?.DeepClone();
        break;
    }
  }

  private void ClearDocument() {
    _tree = null;
    _note = null;
    _message = null;
    _rows.Items = [];
    _viewer.Lines = [];
  }

  #endregion

  #region Saving

  /// Writes the open file when it has changes, then calls then; a failure is shown, and then
  /// is not called. A file that does not hold what was read of it any more, because the
  /// server or a mod wrote it meanwhile, is written only with overwrite: the user is asked
  /// whether to overwrite it, to read it again, or to do neither.
  private void Save(Action? then = null, bool overwrite = false) {
    if (_tree is not { Dirty: true } tree || _open?.Path is not { } path) {
      then?.Invoke();
      return;
    }

    string text = tree.Serialize();
    string title = ModConfigText.SaveTitle(_open.Name);
    string? source = _text;
    LipClient client = Context.Client;
    Context.RunOperation(
        title,
        async _ => {
          // A configuration file that does not exist is not created.
          if (await client.ReadConfigFile(path) is not { } now) {
            return Saved.Gone;
          }

          if (!overwrite && now != source) {
            return Saved.Changed;
          }

          await client.WriteConfigFile(path, text);
          return Saved.Written;
        },
        saved => {
          if (saved == Saved.Gone) {
            Context.Message(title, ModConfigText.Gone, Theme.Bad);
            return;
          }

          if (saved == Saved.Changed) {
            // Esc presses the last button, which changes nothing, and so does Enter at first.
            Context.Show(new ConfirmDialog(
                title,
                [
                  new StyledLine(CommonText.ChangedOnDisk),
                  new StyledLine(ModConfigText.ReloadDetail, Theme.Muted),
                ],
                [CommonText.Overwrite, ModConfigText.Reload, CommonText.Cancel],
                choice => {
                  if (choice == 0) {
                    Save(then, overwrite: true);
                  } else if (choice == 1 && ReferenceEquals(tree, _tree)) {
                    // The file is read again, which drops the changes. A user who was on
                    // their way elsewhere goes on, as after Discard; one who saved with the
                    // button is shown the file where they were.
                    _refocus = then is null;
                    Discard();
                    then?.Invoke();
                  }
                }) { Selected = 2 });
            return;
          }

          tree.MarkSaved(text);
          if (ReferenceEquals(tree, _tree)) {
            _text = text;
          }

          Context.Toast(
              Context.ServerRunning ? ModConfigText.SavedWhileRunning : CommonText.Saved,
              ToastKind.Good);
          then?.Invoke();
        });
  }

  /// Drops the changes of the open file: it is read again.
  private void Discard() => Open(_open);

  private void AskDiscard() =>
      Context.Confirm(
          CommonText.DiscardTitle, CommonText.DiscardQuestion, CommonText.Discard, Discard);

  /// Asks whether to save or discard the changes of the open file, and calls then once they
  /// are saved or discarded.
  private void AskUnsaved(Action then) {
    if (!Dirty) {
      then();
      return;
    }

    Context.Show(new ConfirmDialog(
        CommonText.UnsavedTitle,
        [
          new StyledLine(_open?.Label ?? "", Theme.Strong),
          new StyledLine(CommonText.UnsavedQuestion),
        ],
        [CommonText.Save, CommonText.Discard, CommonText.Cancel],
        choice => {
          switch (choice) {
            case 0:
              Save(then);
              break;
            case 1:
              Discard();
              then();
              break;
          }
        }));
  }

  #endregion

  #region Keys

  /// Puts the focus on something that takes keys. False when the file has nothing that does:
  /// the Config page then takes the focus back.
  public bool Settle() {
    if (_focus == Area.Buttons && !Dirty) {
      _focus = Area.Document;
    }

    return Focusable;
  }

  /// Handles a key while the editor has the focus; false when it does not take it. Esc and ←
  /// on the top level of the file or on the buttons, Tab past the buttons and Shift+Tab past
  /// the file are left to the Config page.
  public bool OnKey(ConsoleKeyInfo key) {
    if (!Settle()) {
      return false;
    }

    if (key.Key == ConsoleKey.Tab) {
      return Ui.IsBackTab(key) ? FocusPrevious() : FocusNext();
    }

    return _focus switch {
      Area.Buttons => ButtonsKey(key),
      _ => _tree is { } tree ? TreeKey(tree, key) : ViewerKey(key),
    };
  }

  private bool FocusNext() {
    if (_focus == Area.Document && Dirty) {
      _focus = Area.Buttons;
      return true;
    }

    return false;
  }

  private bool FocusPrevious() {
    if (_focus == Area.Document) {
      return false;
    }

    _focus = Area.Document;
    return true;
  }

  private bool TreeKey(JsonTree tree, ConsoleKeyInfo key) {
    switch (key.Key) {
      case ConsoleKey.Escape or ConsoleKey.LeftArrow:
        if (tree.Up() is not { } selected) {
          return false;
        }

        _rows.Items = tree.Rows();
        _rows.Selected = selected;
        return true;
      case ConsoleKey.Enter:
        if (_rows.HasCurrent) {
          Activate(tree, _rows.Current);
        }

        return true;
      case ConsoleKey.Spacebar:
        if (_rows.HasCurrent && _rows.Current is { IsBoolean: true, ReadOnly: false } row) {
          Toggle(tree, row);
        }

        return true;
    }

    if (_rows.OnKey(key)) {
      return true;
    }

    if (key.Key == ConsoleKey.DownArrow && Dirty) {
      _focus = Area.Buttons;
      return true;
    }

    return false;
  }

  private bool ViewerKey(ConsoleKeyInfo key) =>
      key.Key is not (ConsoleKey.Escape or ConsoleKey.LeftArrow) && _viewer.OnKey(key);

  private bool ButtonsKey(ConsoleKeyInfo key) {
    if (_buttons.OnKey(key)) {
      return true;
    }

    if (key.Key is ConsoleKey.UpArrow or ConsoleKey.Escape) {
      _focus = Area.Document;
      return true;
    }

    return false;
  }

  /// What Enter does on a row of the tree.
  private void Activate(JsonTree tree, TreeRow row) {
    if (row.Kind == TreeRowKind.Add) {
      Context.Show(new ValueDialog(
          ModConfigText.AddTitle, ModConfigText.Value, "", "42",
          text => {
            if (ReferenceEquals(tree, _tree)) {
              JsonNode? value = JsonConfigFile.ParseValue(text);
              if (!Allowed(tree, tree.Pointer, level => (level as JsonArray)?.Add(value?.DeepClone()))) {
                return;
              }

              int added = tree.Add(value);
              _rows.Items = tree.Rows();
              _rows.Selected = Math.Max(0, added);
            }
          },
          text => text.Trim().Length == 0 ? CommonText.Required
              : tree.IsToml && !TomlConfigFile.CanHold(JsonConfigFile.ParseValue(text))
                  ? ModConfigText.NoNullInToml
              : null));
    } else if (row.ReadOnly) {
      // The details area says why.
    } else if (row.Kind == TreeRowKind.Element) {
      Context.ShowMenu(
          row.Name,
          new MenuItem(
              row.IsContainer ? ModConfigText.Open
                  : row.IsBoolean ? ModConfigText.Toggle
                  : ModConfigText.Edit,
              () => Change(tree, row)),
          new MenuItem(ModConfigText.Remove, () => {
            if (ReferenceEquals(tree, _tree)
                && Allowed(tree, tree.Pointer, level => (level as JsonArray)?.RemoveAt(row.Index))) {
              tree.Remove(row);
              _rows.Items = tree.Rows();
            }
          }));
    } else {
      Change(tree, row);
    }
  }

  /// Opens the object or the array of a row, switches its boolean, or asks for its value.
  private void Change(JsonTree tree, TreeRow row) {
    if (!ReferenceEquals(tree, _tree)) {
      return;
    }

    if (row.IsContainer) {
      tree.Open(row, _rows.Selected);
      _rows.Items = tree.Rows();
      _rows.Selected = 0;
      return;
    }

    if (row.IsBoolean) {
      Toggle(tree, row);
      return;
    }

    JsonNode? current = row.Value;
    JsonValueKind kind = current?.GetValueKind() ?? JsonValueKind.Null;
    string before = JsonConfigFile.EditText(current);
    Context.Show(new ValueDialog(
        row.Kind == TreeRowKind.Value ? ModConfigText.Value : row.Name, KindLabel(kind), before,
        "",
        text => {
          if (ReferenceEquals(tree, _tree) && text != before
              && JsonConfigFile.TryEdit(current, text, out JsonNode? edited, out _)
              && tree.Rejects(tree.PointerOf(row), level => SetIn(level, row, edited)) is null) {
            tree.Set(row, edited);
            _rows.Items = tree.Rows();
          }
        },
        text =>
            !JsonConfigFile.TryEdit(current, text, out JsonNode? edited, out _)
                ? kind == JsonValueKind.Number ? ModConfigText.NotNumber : ModConfigText.NotScalar
                : text == before ? null
                : tree.Rejects(tree.PointerOf(row), level => SetIn(level, row, edited)) is { } why
                    ? ModConfigText.SchemaRejects(why)
                : null));
  }

  /// Switches the boolean of a row, when the schema allows it.
  private void Toggle(JsonTree tree, TreeRow row) {
    bool value = row.Value!.GetValueKind() != JsonValueKind.True;
    if (Allowed(tree, tree.PointerOf(row), level => SetIn(level, row, JsonValue.Create(value)))) {
      tree.Toggle(row);
      _rows.Items = tree.Rows();
    }
  }

  private static string KindLabel(JsonValueKind kind) => kind switch {
    JsonValueKind.String => ModConfigText.Text,
    JsonValueKind.Number => ModConfigText.Number,
    JsonValueKind.True or JsonValueKind.False => ModConfigText.Boolean,
    _ => ModConfigText.Value,
  };

  #endregion

  #region Drawing

  /// Draws the open file in area, with the buttons below it. focused: whether the editor takes
  /// the keys.
  public void Draw(ScreenBuffer screen, Rect area, bool focused) {
    Settle();
    if (area.Width < 1 || area.Height < 1) {
      return;
    }

    // While the server runs, the last row says that it may not see a change until it restarts.
    if (Context.ServerRunning && area.Height > 3) {
      screen.WriteFit(
          area.X, area.Bottom - 1, area.Width, ModConfigText.MayNeedRestart, Theme.Warning);
      area = area.Shrink(bottom: 1);
    }

    DrawDocument(screen, area, focused, _open?.Label ?? "");
  }

  /// Draws the open file in rect: head, the name of the file, starts the line that says where
  /// in the file the rows are.
  private void DrawDocument(ScreenBuffer screen, Rect rect, bool focused, string head) {
    if (rect.Width < 1 || rect.Height < 1) {
      return;
    }

    if (_message is { } message) {
      List<string> lines = TextWidth.Wrap(message(), rect.Width);
      for (int i = 0; i < lines.Count && i < rect.Height; i++) {
        screen.Write(rect.X, rect.Y + i, lines[i], Theme.Muted, rect.Right);
      }

      return;
    }

    if (_tree is not { } tree) {
      screen.WriteFit(rect.X, rect.Y, rect.Width, head, Theme.Strong);
      List<string> note = TextWidth.Wrap(_note?.Invoke() ?? "", rect.Width);
      int rows = Math.Min(note.Count, 2);
      for (int i = 0; i < rows && i + 1 < rect.Height; i++) {
        screen.WriteFit(rect.X, rect.Y + 1 + i, rect.Width, note[i], Theme.Warning);
      }

      _viewer.Draw(screen, rect.Shrink(top: rows + 2));
      return;
    }

    // Where the rows are, and whether the file has changes.
    string unsaved = tree.Dirty ? ModConfigText.Unsaved : "";
    int room = rect.Width - (unsaved.Length > 0 ? TextWidth.Of(unsaved) + 2 : 0);
    screen.WriteFit(rect.X, rect.Y, room, Location(head, tree.Location, room), Theme.Strong);
    if (room > 0) {
      screen.Write(
          rect.Right - TextWidth.Of(unsaved), rect.Y, unsaved, Theme.Warning, rect.Right);
    }

    // Below the rows: a line about the selected one, and the buttons.
    Rect list = rect.Shrink(top: 1, bottom: 3);
    IReadOnlyList<TreeRow> items = _rows.Items;
    _nameWidth = Math.Clamp(
        items.Count == 0 ? 0 : items.Max(row => TextWidth.Of(row.Name)),
        0, Math.Max(6, list.Width * 2 / 5));
    _valueWidth = Math.Max(1, list.Width - (_nameWidth > 0 ? _nameWidth + 2 : 0));
    _rows.Draw(screen, list, focused && _focus == Area.Document);

    int y = rect.Bottom - 3;
    if (y > rect.Y) {
      screen.Write(rect.X, y, new string('─', rect.Width), Theme.Border);
      screen.WriteFit(
          rect.X, y + 1, rect.Width, _rows.HasCurrent ? Detail(_rows.Current) : "", Theme.Muted);
    }

    if (rect.Height > 1) {
      _buttons.Draw(
          screen, rect.X, rect.Bottom - 1, focused && _focus == Area.Buttons, rect.Right);
    }
  }

  /// The name of the file and the levels below it down to the one shown, without the first of
  /// them when they do not fit width columns.
  private static string Location(string head, IReadOnlyList<string> levels, int width) {
    const string Separator = " › ";
    string text = string.Join(Separator, [head, .. levels]);
    for (int skip = 0; skip < levels.Count && TextWidth.Of(text) > width; skip++) {
      text = "…" + Separator + string.Join(Separator, levels.Skip(skip));
    }

    return text;
  }

  /// The row of a file in the list of the Config page, in width columns, marked while the file
  /// has changes that are not saved. The mark is never cut off: the label is cut to the room
  /// that is left.
  public StyledLine FileRow(int index, int width) {
    const string Mark = " ●";
    FileItem item = _files.Items[index];
    bool dirty = Dirty && item == _open;
    int room = Math.Max(1, width - (dirty ? TextWidth.Of(Mark) : 0));
    StyledLine line = new(FitLabel(item, room), item.Path is null ? Theme.Muted : default);
    return dirty ? line.Add(Mark, Theme.Warning) : line;
  }

  /// The columns of the widest label of the files, with the mark of changes.
  public int WidestFile =>
      _files.Items.Count == 0 ? 0 : _files.Items.Max(item => TextWidth.Of(item.Label)) + 2;

  /// The label of a row of the list of files in at most width columns. One that is longer
  /// keeps the mod, and the end of the name of the file behind an ellipsis, as in
  /// "LeviOptimize · …g/config.json"; where the mod leaves the name too little room, the
  /// label is cut in its middle.
  private static string FitLabel(FileItem item, int width) {
    // The least of the name of a file that still tells files apart.
    const int LeastName = 8;
    if (item.Path is null || TextWidth.Of(item.Label) <= width) {
      return PackageCells.FitMiddle(item.Label, width);
    }

    string mod = item.Label[..^item.Name.Length];
    int room = width - TextWidth.Of(mod);
    return room >= Math.Min(LeastName, TextWidth.Of(item.Name))
        ? mod + TextWidth.FitEnd(item.Name, room)
        : PackageCells.FitMiddle(item.Label, width);
  }

  /// A row of the tree: its name, in a column, and its value.
  private StyledLine Row(TreeRow row) {
    if (row.Kind == TreeRowKind.Add) {
      return new StyledLine("+ " + ModConfigText.AddValue, Theme.Accent);
    }

    StyledLine line = new();
    if (_nameWidth > 0) {
      string name = TextWidth.Fit(row.Name, _nameWidth);
      line.Add(
          name + new string(' ', _nameWidth - TextWidth.Of(name) + 2),
          row.ReadOnly ? Theme.Muted : default);
    }

    (string text, Style style) = row.Value switch {
      JsonObject o => ($"{{…}} {ModConfigText.Items(o.Count)}", Theme.Accent),
      JsonArray a => ($"[…] {ModConfigText.Items(a.Count)}", Theme.Accent),
      null => ("null", Theme.Muted),
      JsonNode value => value.GetValueKind() switch {
        JsonValueKind.String => (JsonConfigFile.Serialize(value).TrimEnd(), default),
        JsonValueKind.True => ("[x] true", Theme.Good),
        JsonValueKind.False => ("[ ] false", default),
        _ => (value.ToJsonString(), Theme.Strong),
      },
    };
    bool invalid = _tree?.Report is { } report && report.HasErrorAtOrBelow(_tree.PointerOf(row));
    return line.Add(
        TextWidth.Fit(text, _valueWidth),
        invalid ? Theme.Bad : row.ReadOnly ? Theme.Muted : style);
  }

  /// One sentence about a row, for the line below the rows: why it is not valid against the
  /// schema, or what the schema says of it, or what kind of value it is.
  private string Detail(TreeRow row) {
    if (row.Kind == TreeRowKind.Add) {
      return ModConfigText.AddDetail;
    }

    if (row.ReadOnly) {
      return row.Name == "$schema" && _tree?.SchemaMember == true
          ? ModConfigText.SchemaDetail
          : ModConfigText.VersionDetail;
    }

    if (_tree is { Report: { } report } tree) {
      string location = tree.PointerOf(row);
      if (report.ErrorsAtOrBelow(location).FirstOrDefault() is { } error) {
        return error;
      }

      string? title = report.Title(location);
      string? description = report.Description(location);
      if (title is not null || description is not null) {
        return title is null ? description!
            : description is null ? title
            : $"{title}: {description}";
      }
    }

    return row.Value switch {
      JsonObject or JsonArray => "",
      null => ModConfigText.Null,
      JsonNode value => KindLabel(value.GetValueKind()),
    };
  }

  #endregion
}
