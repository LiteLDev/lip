using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lip.Cli.Host;
using Lip.Cli.Internal;
using Lip.Cli.Modules.ModConfig;
using Lip.Cli.Tui.I18n;
using Lip.Cli.Tui.Widgets;
using Lip.Sdk;
using Lip.Sdk.Engine;

namespace Lip.Cli.Tui.Pages.ModConfig;

/// The mod part of the Config page: delegates file listing, reading, schema validation, editing,
/// and saving to Lip.Sdk.ModConfig.
public sealed class ModConfigEditor {
  private enum Saved {
    Written,
    Gone,
    Changed,
  }

  private sealed record FileItem(string Mod, string ModDirectory, string? RelativePath) {
    public string? FullPath => RelativePath is null
        ? null
        : Path.Join(ModDirectory, RelativePath.Replace('/', Path.DirectorySeparatorChar));

    public string Label => RelativePath is null ? Mod : $"{Mod} · {RelativePath}";
  }

  private enum Area {
    Document,
    Buttons,
  }

  private readonly Func<bool> _shown;
  private readonly ListView<FileItem> _files;
  private readonly ListView<TreeRow> _rows;
  private readonly TextViewer _viewer = new();
  private readonly ButtonRow _buttons;
  private Area _focus;
  private bool _loaded;
  private string? _error;
  private string _workspace;
  private int _load;
  private int _read;
  private FileItem? _open;
  private string? _text;
  private JsonTree? _tree;
  private Func<string>? _note;
  private Func<string>? _message;
  private bool _refocus;
  private bool _refocused;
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

  private AppContext Context { get; }

  public bool Dirty => _tree?.Dirty == true;

  public bool Loaded => _loaded;

  public string? Error => _error;

  public int FileCount => _files.Items.Count;

  public int Selected => _files.Selected;

  public bool NoMods => _loaded && _error is null && _files.Items.Count == 0;

  public bool Focusable => _tree is not null || _note is not null;

  public string? Message => _message?.Invoke();

  public IReadOnlyList<Hint> Hints {
    get {
      Settle();
      if (_focus == Area.Buttons) {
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

  public void OnShown() {
    if (!Dirty) {
      Load();
    }
  }

  public void OnWorkspaceChanged() {
    if (Context.Workspaces.Same(_workspace, Context.Workspace)) {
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

  public void ConfirmDiscard(Action then) => AskUnsaved(then);

  public bool TabIn(bool backward, bool fileOnly = false) {
    if (!Focusable) {
      return false;
    }

    _focus = backward && !fileOnly && Dirty ? Area.Buttons : Area.Document;
    return true;
  }

  public void Select(int index) {
    if (index == _files.Selected && _open is not null && _open == _files.Current) {
      return;
    }

    _files.Selected = index;
    _focus = Area.Document;
    Open(_files.HasCurrent ? _files.Current : null);
  }

  public bool TakeRefocus() {
    bool refocused = _refocused;
    _refocused = false;
    return refocused;
  }

  private void Load() {
    int load = ++_load;
    LipWorkspace client = Context.Client;
    string root = client.WorkspaceRoot;
    Context.Background(
        async () => {
          Engine engine = await client.OpenEngineAsync();
          IReadOnlyList<InstalledPackage> packages = await engine.PackagesAsync();
          SortedSet<string> modNames = new(StringComparer.OrdinalIgnoreCase);
          foreach (InstalledPackage pkg in packages) {
            foreach (string f in pkg.Files) {
              if (f.StartsWith("mods/", StringComparison.Ordinal)) {
                string rest = f["mods/".Length..];
                int slash = rest.IndexOf('/');
                if (slash > 0) {
                  modNames.Add(rest[..slash]);
                }
              }
            }
          }

          string modsRoot = client.FileSystem.Path.Join(root, "mods");
          if (client.FileSystem.Directory.Exists(modsRoot)) {
            foreach (string dir in client.FileSystem.Directory.EnumerateDirectories(modsRoot)) {
              string name = client.FileSystem.Path.GetFileName(dir);
              if (!string.IsNullOrEmpty(name) && !name.StartsWith('.')) {
                modNames.Add(name);
              }
            }
          }

          List<FileItem> items = [];
          foreach (string mod in modNames.Order(StringComparer.OrdinalIgnoreCase)) {
            string modDir = client.FileSystem.Path.Join(root, "mods", mod);
            IReadOnlyList<string> files = Lip.Cli.Modules.ModConfig.ModConfig.Files(modDir);
            if (files.Count == 0) {
              items.Add(new FileItem(mod, modDir, null));
            } else {
              foreach (string rel in files) {
                items.Add(new FileItem(mod, modDir, rel));
              }
            }
          }

          return (IReadOnlyList<FileItem>)items;
        },
        items => {
          if (load == _load) {
            ListRead(items, null);
          }
        },
        exception => {
          if (load == _load) {
            ListRead([], exception.Message);
          }
        });
  }

  private void ListRead(IReadOnlyList<FileItem> items, string? error) {
    if (error is not null && Dirty) {
      return;
    }

    FileItem? open = _open;
    _files.Items = items;
    _error = error;
    _loaded = true;
    if (open is not null && _files.Select(item => item == open)) {
      if (!Dirty) {
        Open(_files.Current, keep: true);
      }

      return;
    }

    if (Dirty) {
      return;
    }

    if (!_files.Select(item => item.RelativePath is not null)) {
      _files.Selected = 0;
    }

    Open(_files.HasCurrent ? _files.Current : null);
  }

  private void Open(FileItem? item, bool keep = false) {
    int read = ++_read;
    if (item != _open) {
      _refocus = false;
    }

    _open = item;
    if (item?.RelativePath is not { } rel || item.FullPath is not { } fullPath) {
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

    LipWorkspace client = Context.Client;
    SchemaSource source = new(item.ModDirectory, client.Host);
    Context.Background(
        async () => {
          if (!client.FileSystem.File.Exists(fullPath)) {
            return (Text: (string?)null, Read: (ReadResult?)null, ParseError: (string?)null);
          }

          string rawText = await client.FileSystem.File.ReadAllTextAsync(fullPath, Encoding.UTF8);
          try {
            ReadResult result = await Lip.Cli.Modules.ModConfig.ModConfig.ReadAsync(source, rel);
            return (Text: (string?)rawText, Read: (ReadResult?)result, ParseError: (string?)null);
          }
          catch (LipException ex) when (ex.Code == CliErrorCodes.ModConfigParse) {
            return (Text: (string?)rawText, Read: (ReadResult?)null, ParseError: (string?)ex.Message);
          }
        },
        loaded => {
          if (read != _read || Dirty
              || (keep && (!Context.Idle || (loaded.Text is not null && loaded.Text == _text)))) {
            return;
          }

          Show(source, rel, loaded.Text, loaded.Read, loaded.ParseError);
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

  private void Show(
      SchemaSource source, string rel, string? text, ReadResult? read, string? parseError) {
    ClearDocument();
    _text = text;
    bool refocus = _refocus;
    _refocus = false;
    if (text is null) {
      _message = () => ModConfigText.Gone;
      return;
    }

    if (read is not null) {
      ConfigEditor editor = Lip.Cli.Modules.ModConfig.ModConfig.Edit(source, rel, read);
      _tree = new JsonTree(editor, read.Format, read.SchemaRef);
      _rows.Items = _tree.Rows();
      _rows.Selected = 0;
      if (read.SchemaError is { } schemaError) {
        Context.Toast(ModConfigText.SchemaNotUsed(schemaError), ToastKind.Warning);
      }

      if (refocus) {
        _focus = Area.Document;
        _refocused = true;
      }

      return;
    }

    bool isJson = rel.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
    string why = parseError ?? "";
    _note = () => $"{(isJson ? ModConfigText.InvalidJson : ModConfigText.InvalidToml)} {why}";
    _viewer.SetText(text.TrimStart('\uFEFF'));
    _viewer.ScrollToStart();
  }

  private void ClearDocument() {
    _tree = null;
    _note = null;
    _message = null;
    _rows.Items = [];
    _viewer.Lines = [];
  }

  private void Save(Action? then = null, bool overwrite = false) {
    if (_tree is not { Dirty: true } tree
        || _open is not { RelativePath: { } rel, FullPath: { } fullPath } item) {
      then?.Invoke();
      return;
    }

    Node value = tree.Value;
    string title = ModConfigText.SaveTitle(rel);
    string? sourceText = _text;
    LipWorkspace client = Context.Client;
    SchemaSource schemaSource = new(item.ModDirectory, client.Host);
    string? writtenText = null;
    Context.RunOperation(
        title,
        async ct => {
          if (!client.FileSystem.File.Exists(fullPath)) {
            return Saved.Gone;
          }

          string now = await client.FileSystem.File.ReadAllTextAsync(fullPath, Encoding.UTF8, ct);
          if (!overwrite && now != sourceText) {
            return Saved.Changed;
          }

          await Lip.Cli.Modules.ModConfig.ModConfig.SaveAsync(schemaSource, rel, value, ct);
          writtenText = await client.FileSystem.File.ReadAllTextAsync(fullPath, Encoding.UTF8, ct);
          return Saved.Written;
        },
        saved => {
          if (saved == Saved.Gone) {
            Context.Message(title, ModConfigText.Gone, Theme.Bad);
            return;
          }

          if (saved == Saved.Changed) {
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
                    _refocus = then is null;
                    Discard();
                    then?.Invoke();
                  }
                }) { Selected = 2 });
            return;
          }

          tree.MarkSaved();
          if (ReferenceEquals(tree, _tree)) {
            _text = writtenText;
          }

          Context.Toast(
              Context.ServerRunning ? ModConfigText.SavedWhileRunning : CommonText.Saved,
              ToastKind.Good);
          then?.Invoke();
        });
  }

  private void Discard() => Open(_open);

  private void AskDiscard() =>
      Context.Confirm(
          CommonText.DiscardTitle, CommonText.DiscardQuestion, CommonText.Discard, Discard);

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

  public bool Settle() {
    if (_focus == Area.Buttons && !Dirty) {
      _focus = Area.Document;
    }

    return Focusable;
  }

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

  private void Activate(JsonTree tree, TreeRow row) {
    if (row.Kind == TreeRowKind.Add) {
      int added = -1;
      Context.Show(new ValueDialog(
          ModConfigText.AddTitle, ModConfigText.Value, "", "42",
          _ => {
            if (ReferenceEquals(tree, _tree)) {
              _rows.Items = tree.Rows();
              _rows.Selected = Math.Max(0, added);
            }
          },
          text => {
            if (text.Trim().Length == 0) {
              return CommonText.Required;
            }

            Node parsed = JsonTree.ParseScalarText(text);
            if (tree.IsToml && parsed.Type == "null") {
              return ModConfigText.NoNullInToml;
            }

            if (ReferenceEquals(tree, _tree)) {
              (int index, string? err) = tree.TryAddElement(parsed);
              if (err is not null) {
                return ModConfigText.SchemaRejects(err);
              }

              added = index;
            }

            return null;
          }));
    } else if (row.ReadOnly) {
    } else if (row.Kind == TreeRowKind.Element) {
      Context.ShowMenu(
          row.Name,
          new MenuItem(
              row.IsContainer ? ModConfigText.Open
                  : row.IsBoolean ? ModConfigText.Toggle
                  : ModConfigText.Edit,
              () => Change(tree, row)),
          new MenuItem(ModConfigText.Remove, () => {
            if (ReferenceEquals(tree, _tree)) {
              if (tree.TryRemove(row) is { } err) {
                Context.Toast(ModConfigText.SchemaRejects(err), ToastKind.Bad);
              } else {
                _rows.Items = tree.Rows();
              }
            }
          }));
    } else {
      Change(tree, row);
    }
  }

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

    Node? current = row.Value;
    string before = JsonTree.EditText(current);
    Context.Show(new ValueDialog(
        row.Kind == TreeRowKind.Value ? ModConfigText.Value : row.Name,
        KindLabel(current?.Type ?? "null"),
        before,
        "",
        _ => {
          if (ReferenceEquals(tree, _tree)) {
            _rows.Items = tree.Rows();
          }
        },
        text => {
          if (!JsonTree.TryEdit(current, text, out Node edited)) {
            return current?.Type == "number" ? ModConfigText.NotNumber : ModConfigText.NotScalar;
          }

          if (ReferenceEquals(tree, _tree) && text != before
              && tree.TrySet(row, edited) is { } err) {
            return ModConfigText.SchemaRejects(err);
          }

          return null;
        }));
  }

  private void Toggle(JsonTree tree, TreeRow row) {
    if (tree.TryToggle(row) is { } err) {
      Context.Toast(ModConfigText.SchemaRejects(err), ToastKind.Bad);
    } else {
      _rows.Items = tree.Rows();
    }
  }

  private static string KindLabel(string type) => type switch {
    "string" => ModConfigText.Text,
    "number" => ModConfigText.Number,
    "boolean" => ModConfigText.Boolean,
    _ => ModConfigText.Value,
  };

  public void Draw(ScreenBuffer screen, Rect area, bool focused) {
    Settle();
    if (area.Width < 1 || area.Height < 1) {
      return;
    }

    if (Context.ServerRunning && area.Height > 3) {
      screen.WriteFit(
          area.X, area.Bottom - 1, area.Width, ModConfigText.MayNeedRestart, Theme.Warning);
      area = area.Shrink(bottom: 1);
    }

    DrawDocument(screen, area, focused, _open?.Label ?? "");
  }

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

    string unsaved = tree.Dirty ? ModConfigText.Unsaved : "";
    int room = rect.Width - (unsaved.Length > 0 ? TextWidth.Of(unsaved) + 2 : 0);
    screen.WriteFit(rect.X, rect.Y, room, Location(head, tree.Location, room), Theme.Strong);
    if (room > 0) {
      screen.Write(
          rect.Right - TextWidth.Of(unsaved), rect.Y, unsaved, Theme.Warning, rect.Right);
    }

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

  private static string Location(string head, IReadOnlyList<string> levels, int width) {
    const string Separator = " › ";
    string text = string.Join(Separator, [head, .. levels]);
    for (int skip = 0; skip < levels.Count && TextWidth.Of(text) > width; skip++) {
      text = "…" + Separator + string.Join(Separator, levels.Skip(skip));
    }

    return text;
  }

  public StyledLine FileRow(int index, int width) {
    const string Mark = " ●";
    FileItem item = _files.Items[index];
    bool dirty = Dirty && item == _open;
    int room = Math.Max(1, width - (dirty ? TextWidth.Of(Mark) : 0));
    StyledLine line = new(FitLabel(item, room), item.RelativePath is null ? Theme.Muted : default);
    return dirty ? line.Add(Mark, Theme.Warning) : line;
  }

  public int WidestFile =>
      _files.Items.Count == 0 ? 0 : _files.Items.Max(item => TextWidth.Of(item.Label)) + 2;

  private static string FitLabel(FileItem item, int width) {
    const int LeastName = 8;
    if (item.RelativePath is null || TextWidth.Of(item.Label) <= width) {
      return PackageCells.FitMiddle(item.Label, width);
    }

    string mod = item.Label[..^item.RelativePath.Length];
    int room = width - TextWidth.Of(mod);
    return room >= Math.Min(LeastName, TextWidth.Of(item.RelativePath))
        ? mod + TextWidth.FitEnd(item.RelativePath, room)
        : PackageCells.FitMiddle(item.Label, width);
  }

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

    (string text, Style style) = row.Value?.Type switch {
      "object" => ($"{{…}} {ModConfigText.Items(row.Value.Keys.Count)}", Theme.Accent),
      "array" => ($"[…] {ModConfigText.Items(row.Value.Children.Count)}", Theme.Accent),
      "string" => (JsonValue.Create(row.Value.Text).ToJsonString(), default),
      "boolean" => row.Value.Bool ? ("[x] true", Theme.Good) : ("[ ] false", default),
      "number" => (row.Value.Text, Theme.Strong),
      _ => ("null", Theme.Muted),
    };
    bool invalid = _tree?.HasErrorAtOrBelow(_tree.PointerOf(row)) == true;
    return line.Add(
        TextWidth.Fit(text, _valueWidth),
        invalid ? Theme.Bad : row.ReadOnly ? Theme.Muted : style);
  }

  private string Detail(TreeRow row) {
    if (row.Kind == TreeRowKind.Add) {
      return ModConfigText.AddDetail;
    }

    if (row.ReadOnly) {
      return row.Name == "$schema" ? ModConfigText.SchemaDetail : ModConfigText.VersionDetail;
    }

    if (_tree is { Report: { } report } tree) {
      string location = tree.PointerOf(row);
      if (tree.ErrorsAtOrBelow(location).FirstOrDefault() is { } error) {
        return error;
      }

      report.Titles.TryGetValue(location, out string? title);
      report.Descriptions.TryGetValue(location, out string? description);
      if (title is not null || description is not null) {
        return title is null ? description!
            : description is null ? title
            : $"{title}: {description}";
      }
    }

    return row.Value?.Type switch {
      "object" or "array" => "",
      "null" or null => ModConfigText.Null,
      string type => KindLabel(type),
    };
  }
}
